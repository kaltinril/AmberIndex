using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F19.7: a layer's file changed outside the editor. A layer with no unsaved changes reloads in place; one with unsaved
/// changes asks whether to reload (losing them) or keep the editor's version, once per disk content; the editor's own save
/// is no change; a deleted file is reported and the layer kept, unsaved. The head says what the disk holds; nothing here
/// touches a disk or a timer.
/// </summary>
public sealed class ExternalChangeTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Run": { "$value": "{Enemy.Speed}" }
          },
          "color": { "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } } }
        }
        """;

    private static readonly byte[] Changed = Encoding.UTF8.GetBytes(Game.Replace("120", "150"));

    private static readonly byte[] Again = Encoding.UTF8.GetBytes(Game.Replace("120", "160"));

    // An empty file, and one cut off midway, as another program's save caught while it writes.
    private static readonly byte[][] Unreadable = [[], Changed[..(Changed.Length / 2)]];

    private static async Task<(EditorViewModel Editor, FakeFileAccess Files, FakePrompt Prompt)> OpenAsync()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Game, "game");
        var prompt = new FakePrompt(discard: false);
        var editor = new EditorViewModel(files, prompt);
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        return (editor, files, prompt);
    }

    private static byte[] Bytes(EditorViewModel editor) => editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    [Fact]
    public async Task A_layer_with_no_unsaved_changes_reloads_in_place_keeping_the_selection_and_expansion_and_clearing_history()
    {
        var (editor, _, prompt) = await OpenAsync();
        editor.Select("color.accent");
        editor.Select("Enemy.Run");
        editor.EditValue("5").ShouldBeTrue();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        editor.CanUndo.ShouldBeTrue();

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.Reloaded);
        Bytes(editor).ShouldBe(Changed);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Run");
        editor.Roots.Single(r => r.Path == "color").IsExpanded.ShouldBeTrue();
        editor.Details.ShouldNotBeNull().Value.ShouldBe("150");
        editor.CanUndo.ShouldBeFalse();
        editor.IsDirty.ShouldBeFalse();
        prompt.ReloadAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_layer_with_unsaved_changes_asks_and_reload_replaces_them_with_the_disk_s_content()
    {
        var (editor, _, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        prompt.Reload = true;

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.Reloaded);
        prompt.ReloadAsked.ShouldBe(["game.tokens.json"]);
        Bytes(editor).ShouldBe(Changed);
        editor.IsDirty.ShouldBeFalse();
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Keeping_the_editor_s_version_leaves_it_unsaved_and_the_same_disk_content_is_not_asked_about_again()
    {
        var (editor, _, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        var mine = Bytes(editor);

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken);
        var again = await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.KeptMine);
        again.ShouldBe(ExternalChange.None);
        prompt.ReloadAsked.Count.ShouldBe(1);
        Bytes(editor).ShouldBe(mine);
        editor.IsDirty.ShouldBeTrue();

        // Undone back to the text it was opened with, it still differs from the disk, so it stays unsaved.
        editor.Undo().ShouldBeTrue();
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task The_editor_s_own_save_is_no_change()
    {
        var (editor, files, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        var version = editor.Document.ShouldNotBeNull().Version;

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], files.Saves.Single().Content, TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.None);
        editor.Document.Version.ShouldBe(version);
        editor.CanUndo.ShouldBeTrue();
        prompt.ReloadAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Content_another_tool_wrote_that_matches_the_editor_s_needs_no_question_and_leaves_the_layer_saved()
    {
        var (editor, _, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("150").ShouldBeTrue();
        editor.IsDirty.ShouldBeTrue();

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], Bytes(editor), TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.None);
        editor.IsDirty.ShouldBeFalse();
        prompt.ReloadAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deleted_file_is_reported_once_and_its_layer_stays_open_with_unsaved_changes()
    {
        var (editor, _, prompt) = await OpenAsync();
        var before = Bytes(editor);

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken);
        var again = await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.Missing);
        again.ShouldBe(ExternalChange.None);
        Bytes(editor).ShouldBe(before);
        editor.Layers[0].IsDirty.ShouldBeTrue();
        editor.IsDirty.ShouldBeTrue();
        prompt.ReloadAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deleted_file_that_comes_back_reloads_when_the_layer_had_no_edits_and_is_saved_when_it_matches()
    {
        var (editor, _, prompt) = await OpenAsync();
        var opened = Bytes(editor);
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Missing);

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], opened, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.None);
        editor.IsDirty.ShouldBeFalse();

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Missing);
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Reloaded);
        Bytes(editor).ShouldBe(Changed);
        editor.IsDirty.ShouldBeFalse();
        prompt.ReloadAsked.ShouldBeEmpty();
    }

    // Moved away and back (a tool's rename-and-replace, a checkout): nothing on disk changed, so nothing is asked.
    [Fact]
    public async Task A_deleted_file_that_comes_back_as_it_was_keeps_the_edits_without_asking()
    {
        var (editor, _, prompt) = await OpenAsync();
        var opened = Bytes(editor);
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        var mine = Bytes(editor);
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Missing);

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[0], opened, TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.None);
        prompt.ReloadAsked.ShouldBeEmpty();
        Bytes(editor).ShouldBe(mine);
        editor.IsDirty.ShouldBeTrue();
        editor.CanUndo.ShouldBeTrue();

        // The baseline is the file as it came back: undone to it, the layer is saved again; gone again, it is reported.
        editor.Undo().ShouldBeTrue();
        editor.IsDirty.ShouldBeFalse();
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Missing);
    }

    // A save that failed part way may leave part of the new bytes in the file: that is the editor's own write, not someone
    // else's change. Unreadable, it waits for the next change; anything else is asked about, never reloaded or dropped
    // silently, until a save succeeds.
    [Fact]
    public async Task After_a_save_failed_part_way_a_change_to_that_file_is_asked_about_until_a_save_succeeds()
    {
        var (editor, files, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        var mine = Bytes(editor);
        files.SaveFailure = new InPlaceFileWriter.PartlyWrittenException(
            "Could not save 'game.tokens.json': Disk full. Its previous content is kept in '.game.tokens.json.1a2b3c4d.backup'.",
            new IOException("Disk full."));
        await Should.ThrowAsync<IOException>(() => editor.SaveAsync(TestContext.Current.CancellationToken));
        var partial = mine[..(mine.Length / 2)];

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], partial, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.None);
        prompt.ReloadAsked.ShouldBeEmpty();
        Bytes(editor).ShouldBe(mine);
        editor.IsDirty.ShouldBeTrue();
        editor.CanUndo.ShouldBeTrue();

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.KeptMine);
        prompt.ReloadAsked.ShouldBe(["game.tokens.json"]);
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], null, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Missing);
        Bytes(editor).ShouldBe(mine);

        files.SaveFailure = null;
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Reloaded);
        prompt.ReloadAsked.Count.ShouldBe(1);
    }

    // A clean layer whose save failed part way is not reloaded without asking either: the file may hold the editor's write.
    [Fact]
    public async Task After_a_save_of_a_clean_layer_failed_part_way_a_change_is_asked_about()
    {
        var (editor, files, prompt) = await OpenAsync();
        files.SaveFailure = new InPlaceFileWriter.PartlyWrittenException("Could not save 'game.tokens.json'.", new IOException("Disk full."));
        await Should.ThrowAsync<IOException>(() => editor.SaveAsync(TestContext.Current.CancellationToken));
        editor.IsDirty.ShouldBeFalse();

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.KeptMine);

        prompt.ReloadAsked.ShouldBe(["game.tokens.json"]);
    }

    // Save as writes the chosen file, never the layer's own, so its failure changes nothing about the layer's file.
    [Fact]
    public async Task After_a_failed_save_as_an_outside_change_reloads_a_clean_layer_and_asks_for_one_with_edits()
    {
        var (editor, files, prompt) = await OpenAsync();
        files.SaveAsFailure = new IOException("The disk is full.");
        await Should.ThrowAsync<IOException>(() => editor.SaveAsAsync(TestContext.Current.CancellationToken));

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Reloaded);
        prompt.ReloadAsked.ShouldBeEmpty();

        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        await Should.ThrowAsync<IOException>(() => editor.SaveAsAsync(TestContext.Current.CancellationToken));

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Again, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.KeptMine);
        prompt.ReloadAsked.ShouldBe(["game.tokens.json"]);
    }

    // A save refused before anything was written (the file is in use, or not writable) leaves the file as it was.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_save_refused_before_writing_an_outside_change_reloads_a_clean_layer_and_asks_for_one_with_edits(bool denied)
    {
        var (editor, files, prompt) = await OpenAsync();
        files.SaveFailure = denied
            ? new UnauthorizedAccessException("Access to the path is denied.")
            : new IOException("The process cannot access the file because it is being used by another process.");
        (await Should.ThrowAsync<Exception>(() => editor.SaveAsync(TestContext.Current.CancellationToken))).ShouldBeSameAs(files.SaveFailure);

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Reloaded);
        prompt.ReloadAsked.ShouldBeEmpty();

        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        await Should.ThrowAsync<Exception>(() => editor.SaveAsync(TestContext.Current.CancellationToken));

        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Again, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.KeptMine);
        prompt.ReloadAsked.ShouldBe(["game.tokens.json"]);
    }

    // Another program's save caught midway (an empty or cut-off file) is not a token file: nothing is reloaded or asked,
    // and the complete write that follows is applied as any change is.
    [Fact]
    public async Task Content_that_does_not_load_waits_for_the_next_change_on_a_clean_layer()
    {
        var (editor, _, prompt) = await OpenAsync();
        var before = Bytes(editor);

        foreach (var unreadable in Unreadable)
        {
            (await editor.ApplyExternalChangeAsync(editor.Layers[0], unreadable, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.None);
            Bytes(editor).ShouldBe(before);
            editor.IsDirty.ShouldBeFalse();
        }

        prompt.ReloadAsked.ShouldBeEmpty();
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], before, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.None);
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Reloaded);
        Bytes(editor).ShouldBe(Changed);
    }

    [Fact]
    public async Task Content_that_does_not_load_waits_for_the_next_change_on_a_layer_with_edits()
    {
        var (editor, _, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        var mine = Bytes(editor);

        foreach (var unreadable in Unreadable)
        {
            (await editor.ApplyExternalChangeAsync(editor.Layers[0], unreadable, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.None);
            Bytes(editor).ShouldBe(mine);
            editor.IsDirty.ShouldBeTrue();
        }

        prompt.ReloadAsked.ShouldBeEmpty();
        (await editor.ApplyExternalChangeAsync(editor.Layers[0], Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.KeptMine);
        prompt.ReloadAsked.ShouldBe(["game.tokens.json"]);
    }

    [Fact]
    public async Task In_a_stack_only_the_changed_layer_reloads_and_the_others_keep_their_unsaved_changes()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = await Stacks.OpenAsync(prompt: prompt);
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();
        var hard = Stacks.Hard.Replace("150", "175");

        var outcome = await editor.ApplyExternalChangeAsync(editor.Layers[1], Encoding.UTF8.GetBytes(hard), TestContext.Current.CancellationToken);

        outcome.ShouldBe(ExternalChange.Reloaded);
        editor.Layers[1].Text().ShouldBe(hard);
        editor.Layers[0].Text().ShouldContain("\"$value\": 11,", Case.Sensitive);
        editor.Layers.Select(layer => layer.IsDirty).ShouldBe([true, false]);
        editor.Select("Enemy.Speed").ShouldBeTrue();
        editor.Details.ShouldNotBeNull().Value.ShouldBe("175");
        prompt.ReloadAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_while_its_layer_s_question_is_shown_waits_and_a_layer_no_longer_open_is_ignored()
    {
        var (editor, _, prompt) = await OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        prompt.ReloadGate = new TaskCompletionSource<bool>();
        var layer = editor.Layers[0];

        var asking = editor.ApplyExternalChangeAsync(layer, Changed, TestContext.Current.CancellationToken);
        (await editor.ApplyExternalChangeAsync(layer, Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.Busy);
        prompt.ReloadGate.SetResult(false);
        (await asking).ShouldBe(ExternalChange.KeptMine);

        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        prompt.Discard = true;
        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await editor.ApplyExternalChangeAsync(layer, Changed, TestContext.Current.CancellationToken)).ShouldBe(ExternalChange.None);
        prompt.ReloadAsked.Count.ShouldBe(1);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F19.2: a save writes every dirty layer back to its own file and leaves the others alone.</summary>
public sealed class LayerSaveTests
{
    [Fact]
    public async Task Save_writes_only_the_dirty_layers_each_to_its_own_file()
    {
        var files = Stacks.Files();
        var editor = await Stacks.OpenAsync(files);
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        var save = files.Saves.ShouldHaveSingleItem();
        save.Name.ShouldBe(Stacks.BaseName);
        files.SavedFiles.ShouldBe(["base"]);
        Encoding.UTF8.GetString(save.Content).ShouldBe(editor.Layers[0].Text());
        editor.IsDirty.ShouldBeFalse();

        editor.Select("Enemy.Hp");
        editor.RenameSelected("Health").ShouldBeTrue();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        files.SavedFiles.ShouldBe(["base", "base", "hard"]);
        editor.Layers.Select(l => l.IsDirty).ShouldBe([false, false]);
    }

    [Fact]
    public async Task Save_with_no_dirty_layer_writes_nothing()
    {
        var files = Stacks.Files();
        var editor = await Stacks.OpenAsync(files);

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        files.Saves.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failing_layer_is_named_and_the_layers_already_written_are_clean()
    {
        var files = Stacks.Files();
        var editor = await Stacks.OpenAsync(files);
        editor.Select("Enemy.Hp");
        editor.RenameSelected("Health").ShouldBeTrue();
        files.FailsFor("hard", new UnauthorizedAccessException("Access denied."));

        var failure = await Should.ThrowAsync<IOException>(() => editor.SaveAsync(TestContext.Current.CancellationToken));

        failure.Message.ShouldContain(Stacks.HardName, Case.Sensitive);
        failure.Message.ShouldContain("Access denied.", Case.Sensitive);
        failure.InnerException.ShouldBeOfType<UnauthorizedAccessException>();
        editor.Layers.Select(l => l.IsDirty).ShouldBe([false, true]);
        editor.IsDirty.ShouldBeTrue();
        editor.IsSaving.ShouldBeFalse();

        files.FailsFor("hard", null);
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        files.SavedFiles.ShouldBe(["base", "hard"]);
        editor.IsDirty.ShouldBeFalse();
    }

    // The layers' bytes are taken together when the save starts, so the files written belong to one state.
    [Fact]
    public async Task An_edit_made_while_the_first_layer_is_written_is_not_half_saved()
    {
        var files = Stacks.Files();
        var editor = await Stacks.OpenAsync(files);
        editor.Select("Enemy.Hp");
        editor.RenameSelected("Health").ShouldBeTrue();
        var texts = editor.Layers.Select(l => l.Text()).ToArray();
        files.SaveGate = new TaskCompletionSource<bool>();

        var save = editor.SaveAsync(TestContext.Current.CancellationToken);
        editor.RenameSelected("Life").ShouldBeTrue();
        files.SaveGate.SetResult(true);
        (await save).ShouldBeTrue();

        files.Saves.Select(s => Encoding.UTF8.GetString(s.Content)).ShouldBe(texts);
        editor.Layers.Select(l => l.IsDirty).ShouldBe([true, true]);
    }

    [Fact]
    public async Task Save_as_moves_only_the_active_layer_to_the_chosen_file()
    {
        var files = Stacks.Files().SavesAs("brutal.tokens.json", "brutal");
        var editor = await Stacks.OpenAsync(files);
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();

        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        files.SaveAses.ShouldHaveSingleItem().SuggestedName.ShouldBe(Stacks.HardName);
        files.OpenElsewhere.ShouldBe(["base"]);
        editor.Layers.Select(l => l.FileName).ShouldBe([Stacks.BaseName, "brutal.tokens.json"]);
        editor.FileName.ShouldBe("brutal.tokens.json");
        editor.Layers.Select(l => l.IsDirty).ShouldBe([true, false]);

        editor.Select("Enemy.Speed");
        editor.EditValue("160").ShouldBeTrue();
        await editor.SaveAsync(TestContext.Current.CancellationToken);
        files.SavedFiles.ShouldBe(["base", "brutal"]);
    }

    [Fact]
    public async Task Save_as_to_another_file_of_the_same_name_says_the_layers_changed()
    {
        // What a head watches follows the layers' files, so a file of the same name in another folder is a change too.
        var files = Stacks.Files().SavesAs(Stacks.HardName, "hard elsewhere");
        var editor = await Stacks.OpenAsync(files);
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        changed.ShouldContain(nameof(EditorViewModel.Layers));
        editor.FileName.ShouldBe(Stacks.HardName);
    }

    [Fact]
    public async Task A_dirty_new_layer_is_asked_where_to_go_under_its_own_name()
    {
        var files = new FakeFileAccess().Returns(Stacks.HardName, Stacks.Hard, "hard").SavesAs(null).SavesAs("new.tokens.json", "new");
        var editor = new EditorViewModel(files);
        await editor.NewAsync(TestContext.Current.CancellationToken);
        editor.AddToken("Armor", "number", "3", null).ShouldBeTrue();
        await editor.AddLayerAsync(TestContext.Current.CancellationToken);
        editor.IsUntitled.ShouldBeFalse();

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        editor.Layers[0].IsDirty.ShouldBeTrue();

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        files.SaveAses.Select(s => s.SuggestedName).ShouldBe(["untitled.tokens.json", "untitled.tokens.json"]);
        editor.Layers.Select(l => l.FileName).ShouldBe(["new.tokens.json", Stacks.HardName]);
        editor.Layers[0].IsUntitled.ShouldBeFalse();
        editor.IsDirty.ShouldBeFalse();
        files.Saves.ShouldBeEmpty();
    }
}

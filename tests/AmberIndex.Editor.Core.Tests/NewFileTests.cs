using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F21.1: a new, empty token file, and Save As, which asks the head where to write the open document.</summary>
public sealed class NewFileTests
{
    private const string Game = """{ "Enemy": { "$type": "number", "Speed": { "$value": 120 } } }""";
    private const string Untitled = "untitled.tokens.json";

    private static byte[] Created => TokenDocument.Create().ToUtf8Bytes();

    [Fact]
    public async Task A_new_document_opens_empty_and_clean()
    {
        var editor = new EditorViewModel(new FakeFileAccess());

        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Created);
        editor.FileName.ShouldBe(Untitled);
        editor.IsUntitled.ShouldBeTrue();
        editor.IsDirty.ShouldBeFalse();
        editor.Roots.ShouldBeEmpty();
        editor.VisibleNodes.ShouldBeEmpty();
        editor.Errors.ShouldBeEmpty();
        editor.SelectedNode.ShouldBeNull();
        editor.Details.ShouldBeNull();
    }

    [Fact]
    public async Task A_new_document_replaces_the_open_file_and_raises_PropertyChanged()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Roots.ShouldBeEmpty();
        editor.SelectedNode.ShouldBeNull();
        editor.FileName.ShouldBe(Untitled);
        changed.ShouldContain(nameof(EditorViewModel.FileName));
        changed.ShouldContain(nameof(EditorViewModel.Document));
        changed.ShouldContain(nameof(EditorViewModel.IsUntitled));
        changed.ShouldContain(nameof(EditorViewModel.Roots));
        changed.ShouldContain(nameof(EditorViewModel.SelectedNode));
    }

    [Fact]
    public async Task Save_as_writes_TokenDocument_Create_bytes_through_IFileAccess()
    {
        var files = new FakeFileAccess().SavesAs("game.tokens.json");
        var editor = new EditorViewModel(files);
        await editor.NewAsync(TestContext.Current.CancellationToken);

        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        var saveAs = files.SaveAses.ShouldHaveSingleItem();
        saveAs.SuggestedName.ShouldBe(Untitled);
        saveAs.Content.ShouldBe(Created);
        files.Saves.ShouldBeEmpty();
        editor.FileName.ShouldBe("game.tokens.json");
        editor.IsUntitled.ShouldBeFalse();
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Reopening_a_saved_new_file_gives_the_same_bytes()
    {
        var first = new FakeFileAccess().SavesAs("game.tokens.json");
        var editor = new EditorViewModel(first);
        await editor.NewAsync(TestContext.Current.CancellationToken);
        await editor.SaveAsAsync(TestContext.Current.CancellationToken);
        var saved = first.SaveAses.ShouldHaveSingleItem().Content;

        var second = new FakeFileAccess().Returns("game.tokens.json", saved);
        var reopened = new EditorViewModel(second);
        await reopened.OpenAsync(TestContext.Current.CancellationToken);
        await reopened.SaveAsync(TestContext.Current.CancellationToken);

        second.Saves.ShouldHaveSingleItem().Content.ShouldBe(Created);
        reopened.Errors.ShouldBeEmpty();
        reopened.Roots.ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_on_a_new_document_asks_where_and_later_saves_write_to_that_file()
    {
        var files = new FakeFileAccess().SavesAs("game.tokens.json");
        var editor = new EditorViewModel(files);
        await editor.NewAsync(TestContext.Current.CancellationToken);

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        files.SaveAses.ShouldHaveSingleItem().SuggestedName.ShouldBe(Untitled);
        files.Saves.ShouldBeEmpty();

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        files.SaveAses.Count.ShouldBe(1);
        files.Saves.ShouldHaveSingleItem().Name.ShouldBe("game.tokens.json");
    }

    [Fact]
    public async Task A_cancelled_save_as_keeps_the_document_new_and_the_next_save_asks_again()
    {
        var files = new FakeFileAccess().SavesAs(null).SavesAs("game.tokens.json");
        var editor = new EditorViewModel(files);
        await editor.NewAsync(TestContext.Current.CancellationToken);

        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        editor.IsUntitled.ShouldBeTrue();
        editor.FileName.ShouldBe(Untitled);

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        files.SaveAses.Count.ShouldBe(2);
        editor.FileName.ShouldBe("game.tokens.json");
    }

    [Fact]
    public async Task Save_as_of_an_edited_file_offers_its_name_writes_its_bytes_and_cleans_it()
    {
        var files = new FakeFileAccess().Returns("a.tokens.json", Game).SavesAs("b.tokens.json");
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        var expected = editor.Document.ShouldNotBeNull().ToUtf8Bytes();

        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        var saveAs = files.SaveAses.ShouldHaveSingleItem();
        saveAs.SuggestedName.ShouldBe("a.tokens.json");
        saveAs.Content.ShouldBe(expected);
        editor.FileName.ShouldBe("b.tokens.json");
        editor.IsDirty.ShouldBeFalse();
        editor.IsUntitled.ShouldBeFalse();
    }

    [Fact]
    public async Task New_over_unsaved_changes_asks_and_keeps_the_file_when_the_user_declines()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game), prompt);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        var document = editor.Document;

        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        prompt.Asked.ShouldBe(["a.tokens.json"]);
        editor.Document.ShouldBeSameAs(document);
        editor.FileName.ShouldBe("a.tokens.json");
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task New_over_unsaved_changes_starts_a_new_document_when_the_user_discards_them()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game), new FakePrompt(discard: true));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");

        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Created);
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Closing_a_new_document_clears_the_editor()
    {
        var editor = new EditorViewModel(new FakeFileAccess());
        await editor.NewAsync(TestContext.Current.CancellationToken);

        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Document.ShouldBeNull();
        editor.FileName.ShouldBeNull();
        editor.IsUntitled.ShouldBeFalse();
    }

    [Fact]
    public async Task Save_as_with_no_file_open_throws()
    {
        var editor = new EditorViewModel(new FakeFileAccess());

        await Should.ThrowAsync<InvalidOperationException>(() => editor.SaveAsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Every_file_command_asked_for_while_a_save_as_runs_does_nothing()
    {
        var files = new FakeFileAccess().Returns("a.tokens.json", Game).SavesAs("b.tokens.json").Returns("c.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        var document = editor.Document;
        files.SaveGate = new TaskCompletionSource<bool>();

        var saveAs = editor.SaveAsAsync(TestContext.Current.CancellationToken);
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        files.SaveGate.SetResult(true);

        (await saveAs).ShouldBeTrue();
        editor.Document.ShouldBeSameAs(document);
        editor.FileName.ShouldBe("b.tokens.json");
        files.SaveAses.Count.ShouldBe(1);
        files.Saves.ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_file_command_asked_for_while_an_open_picks_its_file_does_nothing()
    {
        var files = new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        files.OpenGate = new TaskCompletionSource();

        var open = editor.OpenAsync(TestContext.Current.CancellationToken);
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.SaveAsAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        files.OpenGate.SetResult();

        (await open).ShouldBeTrue();
        editor.FileName.ShouldBe("b.tokens.json");
        files.Saves.ShouldBeEmpty();
        files.SaveAses.ShouldBeEmpty();
    }
}

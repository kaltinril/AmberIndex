using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F04.7 (T04.7.1): closing the file, or opening another, asks before discarding unsaved changes.</summary>
public sealed class UnsavedChangesTests
{
    private const string Game = """{ "Enemy": { "$type": "number", "Speed": { "$value": 120 } } }""";

    [Fact]
    public async Task Opening_over_unsaved_changes_asks_and_keeps_the_file_when_the_user_declines()
    {
        var files = new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", Game);
        var prompt = new FakePrompt(discard: false);
        var editor = await DirtyEditor(files, prompt);
        var document = editor.Document;

        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        prompt.Asked.ShouldBe(["a.tokens.json"]);
        editor.Document.ShouldBeSameAs(document);
        editor.FileName.ShouldBe("a.tokens.json");
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task Opening_over_unsaved_changes_opens_when_the_user_discards_them()
    {
        var files = new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", Game);
        var editor = await DirtyEditor(files, new FakePrompt(discard: true));

        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.FileName.ShouldBe("b.tokens.json");
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Opening_over_a_clean_file_does_not_ask()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", Game), prompt);
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        prompt.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Closing_a_clean_file_clears_the_editor_without_asking()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game), prompt);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        prompt.Asked.ShouldBeEmpty();
        editor.Document.ShouldBeNull();
        editor.FileName.ShouldBeNull();
        editor.Roots.ShouldBeEmpty();
        editor.Errors.ShouldBeEmpty();
        editor.SelectedNode.ShouldBeNull();
        changed.ShouldContain(nameof(EditorViewModel.Document));
        changed.ShouldContain(nameof(EditorViewModel.Roots));
    }

    [Fact]
    public async Task Closing_unsaved_changes_asks_and_keeps_the_file_when_the_user_declines()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = await DirtyEditor(new FakeFileAccess().Returns("a.tokens.json", Game), prompt);

        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        prompt.Asked.ShouldBe(["a.tokens.json"]);
        editor.Document.ShouldNotBeNull();
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task Closing_unsaved_changes_closes_when_the_user_discards_them()
    {
        var editor = await DirtyEditor(new FakeFileAccess().Returns("a.tokens.json", Game), new FakePrompt(discard: true));

        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Document.ShouldBeNull();
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Closing_with_no_file_open_does_nothing()
    {
        var editor = new EditorViewModel(new FakeFileAccess(), new FakePrompt(discard: false));

        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Document.ShouldBeNull();
    }

    [Fact]
    public void A_null_prompt_throws()
    {
        Should.Throw<ArgumentNullException>(() => new EditorViewModel(new FakeFileAccess(), null!)).ParamName.ShouldBe("prompt");
    }

    private static async Task<EditorViewModel> DirtyEditor(FakeFileAccess files, FakePrompt prompt)
    {
        var editor = new EditorViewModel(files, prompt);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();
        editor.IsDirty.ShouldBeTrue();
        return editor;
    }
}

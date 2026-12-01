using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F04.7: the dirty flag, and saving the open file through <see cref="IFileAccess"/> exactly as the library writes it.</summary>
public sealed class SaveTests
{
    private const string Game = "{\r\n  // tuning\r\n  \"Enemy\": {\r\n    \"$type\": \"number\",\r\n    \"Speed\": { \"$value\": 120, },\r\n    \"Hp\": { \"$value\": \"{Enemy.Speed}\" }\r\n  }\r\n}";

    private static readonly byte[] GameWithBom = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Game)];

    [Fact]
    public async Task A_freshly_opened_file_is_not_dirty()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task An_applied_edit_makes_the_file_dirty_and_raises_PropertyChanged()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.EditValue("140").ShouldBeTrue();

        editor.IsDirty.ShouldBeTrue();
        changed.ShouldContain(nameof(EditorViewModel.IsDirty));
    }

    [Theory]
    [InlineData("fast")]
    [InlineData("1e400")]
    [InlineData("120.0")]
    public async Task A_refused_or_unchanged_edit_leaves_the_file_clean(string text)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue(text);

        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Saving_an_untouched_file_writes_exactly_the_bytes_it_was_opened_from()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", GameWithBom);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        var save = files.Saves.ShouldHaveSingleItem();
        save.Name.ShouldBe("game.tokens.json");
        save.Content.ShouldBe(GameWithBom);
    }

    [Fact]
    public async Task Saving_an_edited_file_writes_what_TokenDocument_Save_writes_and_clears_the_dirty_flag()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", GameWithBom);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        var expected = new MemoryStream();
        editor.Document.ShouldNotBeNull().Save(expected);
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        files.Saves.ShouldHaveSingleItem().Content.ShouldBe(expected.ToArray());
        editor.IsDirty.ShouldBeFalse();
        changed.ShouldBe([nameof(EditorViewModel.IsSaving), nameof(EditorViewModel.IsSaving), nameof(EditorViewModel.IsDirty)]);
    }

    [Fact]
    public async Task A_saved_file_reopened_and_saved_with_no_edits_is_byte_identical()
    {
        var first = new FakeFileAccess().Returns("game.tokens.json", GameWithBom);
        var editor = new EditorViewModel(first);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("0.35");
        await editor.SaveAsync(TestContext.Current.CancellationToken);
        var saved = first.Saves.ShouldHaveSingleItem().Content;

        var second = new FakeFileAccess().Returns("game.tokens.json", saved);
        var reopened = new EditorViewModel(second);
        await reopened.OpenAsync(TestContext.Current.CancellationToken);
        await reopened.SaveAsync(TestContext.Current.CancellationToken);

        second.Saves.ShouldHaveSingleItem().Content.ShouldBe(saved);
        reopened.Select("Enemy.Hp");
        reopened.Details.ShouldNotBeNull().Value.ShouldBe("0.35");
    }

    [Fact]
    public async Task A_cancelled_save_keeps_the_file_dirty()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        files.CancelSaves = true;

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task An_edit_after_a_save_makes_the_file_dirty_again()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        await editor.SaveAsync(TestContext.Current.CancellationToken);

        editor.EditValue("150");

        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task Opening_another_file_starts_clean()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", Game));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");

        await editor.OpenAsync(TestContext.Current.CancellationToken);

        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Saving_with_no_file_open_throws()
    {
        var editor = new EditorViewModel(new FakeFileAccess());

        await Should.ThrowAsync<InvalidOperationException>(() => editor.SaveAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_save_requested_while_one_runs_writes_nothing_and_the_first_one_cleans_the_file()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        files.SaveGate = new TaskCompletionSource<bool>();

        var first = editor.SaveAsync(TestContext.Current.CancellationToken);
        editor.IsSaving.ShouldBeTrue();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        files.SaveGate.SetResult(true);

        (await first).ShouldBeTrue();
        files.Saves.Count.ShouldBe(1);
        editor.IsSaving.ShouldBeFalse();
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task An_edit_made_while_a_save_runs_leaves_the_file_dirty()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        files.SaveGate = new TaskCompletionSource<bool>();

        var save = editor.SaveAsync(TestContext.Current.CancellationToken);
        editor.EditValue("150").ShouldBeTrue();
        files.SaveGate.SetResult(true);
        await save;

        Encoding.UTF8.GetString(files.Saves.ShouldHaveSingleItem().Content).ShouldContain("140", Case.Sensitive);
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task IsSaving_raises_PropertyChanged_when_a_save_starts_and_ends()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        var saving = new List<bool>();
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorViewModel.IsSaving))
            {
                saving.Add(editor.IsSaving);
            }
        };

        await editor.SaveAsync(TestContext.Current.CancellationToken);

        saving.ShouldBe([true, false]);
    }

    [Fact]
    public async Task A_save_that_fails_ends_the_save_and_keeps_the_file_dirty()
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140");
        files.SaveFailure = new IOException("disk full");

        await Should.ThrowAsync<IOException>(() => editor.SaveAsync(TestContext.Current.CancellationToken));

        editor.IsSaving.ShouldBeFalse();
        editor.IsDirty.ShouldBeTrue();
        files.SaveFailure = null;
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
    }
}

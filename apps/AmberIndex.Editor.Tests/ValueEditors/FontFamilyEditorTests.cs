using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>fontFamily</c> editor: an ordered list of names to rename, reorder, remove and add to.</summary>
public sealed class FontFamilyEditorTests
{
    private static (FontFamilyEditor Editor, EditorEvents Events, Window Window) Show()
    {
        var editor = new FontFamilyEditor(Samples.Get<TokenFontFamily>("fontFamily"));
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor));
    }

    [Fact]
    public Task Removing_a_name_commits_the_rest_in_order() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Click(editor.Parts<Button>("RemoveFontButton")[1]);

        events.Commits.ShouldBe([new TokenFontFamily("Inter", "sans-serif")]);
        editor.Parts<TextBox>("FontNameBox").Count.ShouldBe(2);
    });

    [Fact]
    public Task Moving_a_name_up_or_down_reorders_it() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Click(editor.Parts<Button>("MoveFontUpButton")[2]);
        window.Click(editor.Parts<Button>("MoveFontDownButton")[0]);

        events.Commits.ShouldBe([new TokenFontFamily("Inter", "sans-serif", "Helvetica"), new TokenFontFamily("sans-serif", "Inter", "Helvetica")]);
        editor.Parts<Button>("MoveFontUpButton")[0].IsEnabled.ShouldBeFalse();
        editor.Parts<Button>("MoveFontDownButton")[2].IsEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task Adding_a_name_appends_it_and_an_empty_name_is_not_added() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Enter(editor.Part<TextBox>("AddFontBox"), "  ");
        window.Enter(editor.Part<TextBox>("AddFontBox"), "Arial");

        events.Commits.ShouldBe([new TokenFontFamily("Inter", "Helvetica", "sans-serif", "Arial")]);
        editor.Part<TextBox>("AddFontBox").Text.ShouldBeNullOrEmpty();
    });

    [Fact]
    public Task Renaming_a_name_in_place_commits_on_Enter() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Enter(editor.Parts<TextBox>("FontNameBox")[0], "Roboto");

        events.Commits.ShouldBe([new TokenFontFamily("Roboto", "Helvetica", "sans-serif")]);
    });

    [Fact]
    public Task The_last_name_cannot_be_removed_or_emptied() => Headless.Run(() =>
    {
        var editor = new FontFamilyEditor(new TokenFontFamily("Inter"));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        editor.Parts<Button>("RemoveFontButton")[0].IsEnabled.ShouldBeFalse();
        window.Enter(editor.Parts<TextBox>("FontNameBox")[0], "");

        events.Commits.ShouldBeEmpty();
        editor.IsValid.ShouldBeFalse();
    });
}

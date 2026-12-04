using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>border</c> editor: color, width and style sub-editors, each change committing the whole border.</summary>
public sealed class BorderEditorTests
{
    private static readonly TokenColor Ink = Samples.Srgb(0.2, 0.2, 0.2);

    private static (BorderEditor Editor, EditorEvents Events, Window Window) Show()
    {
        var editor = new BorderEditor(Samples.Get<TokenBorder>("border"));
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor));
    }

    [Fact]
    public Task Each_part_commits_the_whole_border() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var solid = new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid);

        window.Enter(editor.Part<DimensionEditor>("WidthEditor").Part<TextBox>("NumberBox"), "3");
        editor.Part<ComboBox>("StyleBox").SelectedIndex = 1;
        Ui.Settle();
        window.Enter(editor.Part<TextBox>("HexBox"), "#000000");

        events.Commits.ShouldBe(
        [
            new TokenBorder(Ink, Samples.Px(3), solid),
            new TokenBorder(Ink, Samples.Px(3), new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed)),
            new TokenBorder(Samples.Srgb(0, 0, 0), Samples.Px(3), new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed)),
        ]);
    });

    [Fact]
    public Task A_problem_in_a_part_is_the_borders_message_shown_once() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Enter(editor.Part<DimensionEditor>("WidthEditor").Part<TextBox>("NumberBox"), "thick");

        events.Commits.ShouldBeEmpty();
        editor.IsValid.ShouldBeFalse();
        editor.ValidationMessage.ShouldNotBeNull().ShouldContain("Not a number", Case.Sensitive);
        editor.Parts<TextBlock>("ValidationText").FindAll(t => t.IsEffectivelyVisible).Count.ShouldBe(1);
    });

    [Fact]
    public Task The_preview_draws_the_border() => Headless.Run(() =>
    {
        var (editor, _, _) = Show();

        var preview = editor.Part<BorderPreview>("BorderPreview");
        preview.Border.ShouldBe(Samples.Get<TokenBorder>("border"));
    });
}

using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>strokeStyle</c> editor: a keyword, or a custom dash pattern with a line cap.</summary>
public sealed class StrokeStyleEditorTests
{
    private static TokenDimension Px(double value) => Samples.Px(value);

    private static (StrokeStyleEditor Editor, EditorEvents Events, Window Window) Show(string sample)
    {
        var editor = new StrokeStyleEditor(Samples.Get<TokenStrokeStyle>(sample));
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor));
    }

    [Fact]
    public Task Picking_a_keyword_commits_it() => Headless.Run(() =>
    {
        var (editor, events, _) = Show("strokeStyle");
        var style = editor.Part<ComboBox>("StyleBox");
        style.SelectedIndex.ShouldBe(1);
        editor.Part<Control>("DashPanel").IsEffectivelyVisible.ShouldBeFalse();

        style.SelectedIndex = 2;
        Ui.Settle();

        events.Commits.ShouldBe([new TokenStrokeStyle(TokenStrokeStyleKeyword.Dotted)]);
    });

    [Fact]
    public Task Picking_custom_dashes_commits_a_starting_pattern_and_shows_its_dashes() => Headless.Run(() =>
    {
        var (editor, events, _) = Show("strokeStyle");

        editor.Part<ComboBox>("StyleBox").SelectedIndex = 8;
        Ui.Settle();

        events.Commits.ShouldBe([new TokenStrokeStyle([Px(4), Px(4)], TokenLineCap.Butt)]);
        editor.Part<Control>("DashPanel").IsEffectivelyVisible.ShouldBeTrue();
        editor.Parts<DimensionEditor>("DashEditor").Count.ShouldBe(2);
    });

    [Fact]
    public Task Editing_adding_and_removing_dashes_and_the_line_cap_each_commit_the_pattern() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("strokeStyleDashes");
        editor.Part<ComboBox>("StyleBox").SelectedIndex.ShouldBe(8);

        window.Enter(editor.Parts<DimensionEditor>("DashEditor")[0].Part<TextBox>("NumberBox"), "6");
        window.Click(editor.Part<Button>("AddDashButton"));
        window.Click(editor.Parts<Button>("RemoveDashButton")[0]);
        editor.Part<ComboBox>("LineCapBox").SelectedIndex = 2;
        Ui.Settle();

        events.Commits.ShouldBe(
        [
            new TokenStrokeStyle([Px(6), Px(2)], TokenLineCap.Round),
            new TokenStrokeStyle([Px(6), Px(2), Px(2)], TokenLineCap.Round),
            new TokenStrokeStyle([Px(2), Px(2)], TokenLineCap.Round),
            new TokenStrokeStyle([Px(2), Px(2)], TokenLineCap.Square),
        ]);
    });

    [Fact]
    public Task The_last_dash_cannot_be_removed() => Headless.Run(() =>
    {
        var editor = new StrokeStyleEditor(new TokenStrokeStyle([Px(3)], TokenLineCap.Butt));
        EditorHost.Show(editor);

        editor.Part<Button>("RemoveDashButton").IsEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task Switching_from_dashes_back_to_a_keyword_commits_the_keyword() => Headless.Run(() =>
    {
        var (editor, events, _) = Show("strokeStyleDashes");

        editor.Part<ComboBox>("StyleBox").SelectedIndex = 0;
        Ui.Settle();

        events.Commits.ShouldBe([new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid)]);
        editor.Part<Control>("DashPanel").IsEffectivelyVisible.ShouldBeFalse();
    });
}

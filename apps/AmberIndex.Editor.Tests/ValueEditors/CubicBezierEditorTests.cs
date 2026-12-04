using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>cubicBezier</c> editor: a curve with two draggable handles, four number fields and the CSS presets.</summary>
public sealed class CubicBezierEditorTests
{
    private static (CubicBezierEditor Editor, EditorEvents Events, Window Window) Show(string sample = "cubicBezier")
    {
        var editor = new CubicBezierEditor(Samples.Get<TokenCubicBezier>(sample));
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor));
    }

    [Fact]
    public Task Picking_a_preset_commits_its_curve() => Headless.Run(() =>
    {
        var (editor, events, _) = Show();
        var presets = editor.Part<ComboBox>("PresetBox");
        presets.SelectedIndex.ShouldBe(4);

        presets.SelectedIndex = 3;
        Ui.Settle();

        events.Commits.ShouldBe([new TokenCubicBezier(0, 0, 0.58, 1)]);
    });

    [Fact]
    public Task A_custom_curve_shows_no_preset() => Headless.Run(() =>
    {
        var (editor, _, _) = Show("cubicBezierCustom");

        editor.Part<ComboBox>("PresetBox").SelectedIndex.ShouldBe(-1);
    });

    [Fact]
    public Task Typing_a_coordinate_commits_it_and_an_x_outside_zero_to_one_is_refused() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Enter(editor.Part<NumberField>("Y1Field").TextBox, "-0.5");
        window.Enter(editor.Part<NumberField>("X1Field").TextBox, "1.5");

        events.Commits.ShouldBe([new TokenCubicBezier(0.42, -0.5, 0.58, 1)]);
        editor.IsValid.ShouldBeFalse();
        editor.ValidationMessage.ShouldNotBeNull().ShouldContain("from 0 to 1", Case.Sensitive);
    });

    [Fact]
    public Task Dragging_a_handle_previews_and_commits_once_with_x_kept_inside_zero_to_one() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var curve = editor.Part<BezierCurveView>("CurveView");

        window.Drag(curve, 1000, 0, from: curve.HandlePoint(1));

        events.Previews.ShouldNotBeEmpty();
        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenCubicBezier>();
        committed.X2.ShouldBe(1);
        committed.Y2.ShouldBe(1);
        (committed.X1, committed.Y1).ShouldBe((0.42, 0));
        editor.Part<NumberField>("X2Field").TextBox.Text.ShouldBe("1");
    });

    [Fact]
    public Task Dragging_the_first_handle_up_raises_its_y() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var curve = editor.Part<BezierCurveView>("CurveView");

        window.Drag(curve, 0, -20, from: curve.HandlePoint(0));

        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenCubicBezier>();
        committed.X1.ShouldBe(0.42);
        committed.Y1.ShouldBeGreaterThan(0.05);
    });

    [Fact]
    public Task Pressing_away_from_the_handles_changes_nothing() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var curve = editor.Part<BezierCurveView>("CurveView");
        var empty = curve.HandlePoint(0) + new Point(0, 40);

        window.Drag(curve, 30, 30, from: empty);

        events.Commits.ShouldBeEmpty();
        events.Previews.ShouldBeEmpty();
    });
}

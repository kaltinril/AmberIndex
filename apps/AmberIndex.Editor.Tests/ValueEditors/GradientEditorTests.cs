using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>gradient</c> editor: a strip with draggable stops; click to add, select to edit, delete.</summary>
public sealed class GradientEditorTests
{
    private static readonly TokenGradient Sample = Samples.Get<TokenGradient>("gradient");

    private static (GradientEditor Editor, EditorEvents Events, Window Window) Show()
    {
        var editor = new GradientEditor(Sample);
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor));
    }

    [Fact]
    public Task Dragging_a_stop_previews_and_commits_its_new_position_once() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var strip = editor.Part<GradientStrip>("GradientStrip");

        window.Drag(strip, strip.PointAt(0.3).X - strip.PointAt(0).X, from: strip.HandlePoint(0));

        events.Previews.ShouldNotBeEmpty();
        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenGradient>();
        committed.Stops.Count.ShouldBe(2);
        committed.Stops[0].Position.ShouldBe(0.3, 0.011);
        committed.Stops[0].Color.ShouldBe(Sample.Stops[0].Color);
        committed.Stops[1].ShouldBe(Sample.Stops[1]);
    });

    [Fact]
    public Task Clicking_the_strip_adds_a_stop_with_the_color_there_and_selects_it() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var strip = editor.Part<GradientStrip>("GradientStrip");

        window.ClickAt(strip, strip.PointAt(0.5));

        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenGradient>();
        committed.Stops.Count.ShouldBe(3);
        committed.Stops[1].ShouldBe(new TokenGradientStop(Samples.Srgb(0.6, 0.3, 0.3), 0.5));
        strip.SelectedIndex.ShouldBe(1);
        editor.Part<NumberField>("PositionField").Value.ShouldBe(0.5);
    });

    [Fact]
    public Task A_stop_added_after_the_last_one_is_appended_and_selected() => Headless.Run(() =>
    {
        var editor = new GradientEditor(new TokenGradient(new TokenGradientStop(Samples.Srgb(1, 0, 0), 0), new TokenGradientStop(Samples.Srgb(0, 0, 1), 0.5)));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);
        var strip = editor.Part<GradientStrip>("GradientStrip");

        window.ClickAt(strip, strip.PointAt(0.8));

        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenGradient>();
        committed.Stops.Count.ShouldBe(3);
        committed.Stops[2].ShouldBe(new TokenGradientStop(Samples.Srgb(0, 0, 1), 0.8));
        strip.SelectedIndex.ShouldBe(2);
        editor.Part<NumberField>("PositionField").Value.ShouldBe(0.8);
    });

    [Fact]
    public Task The_selected_stops_position_and_color_are_edited_below_the_strip() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var strip = editor.Part<GradientStrip>("GradientStrip");

        window.ClickAt(strip, strip.HandlePoint(1));
        strip.SelectedIndex.ShouldBe(1);
        events.Commits.ShouldBeEmpty();
        window.Enter(editor.Part<NumberField>("PositionField").TextBox, "0.75");
        window.Enter(editor.Part<TextBox>("HexBox"), "#000000");

        events.Commits.ShouldBe(
        [
            new TokenGradient(Sample.Stops[0], new TokenGradientStop(Sample.Stops[1].Color, 0.75)),
            new TokenGradient(Sample.Stops[0], new TokenGradientStop(Samples.Srgb(0, 0, 0), 0.75)),
        ]);
    });

    [Fact]
    public Task Deleting_the_selected_stop_with_the_button_or_the_Delete_key_until_one_is_left() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var strip = editor.Part<GradientStrip>("GradientStrip");

        window.ClickAt(strip, strip.PointAt(0.5));
        window.Click(editor.Part<Button>("DeleteStopButton"));
        window.ClickAt(strip, strip.HandlePoint(0));
        window.Press(Key.Delete);

        events.Commits.Count.ShouldBe(3);
        events.Commits[1].ShouldBe(Sample);
        events.Commits[2].ShouldBe(new TokenGradient(Sample.Stops[1]));
        editor.Part<Button>("DeleteStopButton").IsEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task Arrow_keys_move_the_selected_stop() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var strip = editor.Part<GradientStrip>("GradientStrip");

        window.ClickAt(strip, strip.HandlePoint(0));
        window.Press(Key.Right);
        window.Press(Key.Right, RawInputModifiers.Shift);

        events.Commits.ShouldBe(
        [
            new TokenGradient(new TokenGradientStop(Sample.Stops[0].Color, 0.01), Sample.Stops[1]),
            new TokenGradient(new TokenGradientStop(Sample.Stops[0].Color, 0.11), Sample.Stops[1]),
        ]);
    });
}

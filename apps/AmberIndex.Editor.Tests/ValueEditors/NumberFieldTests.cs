using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>
/// The reusable number field: typing (with arithmetic), Enter and focus loss commit; arrows, the wheel and dragging the
/// handle step and scrub; nothing commits when nothing changed.
/// </summary>
public sealed class NumberFieldTests
{
    private static (NumberField Field, Window Window, List<NumberFieldEventArgs> Commits, List<NumberFieldEventArgs> Previews) Show(NumberField field)
    {
        var commits = new List<NumberFieldEventArgs>();
        var previews = new List<NumberFieldEventArgs>();
        field.ValueCommitted += (_, e) => commits.Add(e);
        field.ValuePreview += (_, e) => previews.Add(e);
        var window = EditorHost.Show(field);
        return (field, window, commits, previews);
    }

    [Fact]
    public Task Typing_arithmetic_and_pressing_Enter_commits_its_result_once_and_shows_it() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 120, Label = "W" });

        window.Enter(field.TextBox, "12*2");

        commits.Count.ShouldBe(1);
        commits[0].Value.ShouldBe(24);
        field.Value.ShouldBe(24);
        field.TextBox.Text.ShouldBe("24");
        field.IsValid.ShouldBeTrue();
    });

    [Fact]
    public Task Losing_the_focus_commits_the_typed_value() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 1 });

        window.Type(field.TextBox, "16+4");
        commits.ShouldBeEmpty();
        window.FocusElsewhere();

        commits.Count.ShouldBe(1);
        commits[0].Value.ShouldBe(20);
    });

    [Fact]
    public Task Focusing_and_leaving_or_retyping_the_same_number_commits_nothing() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 120 });
        field.TextBox.Text.ShouldBe("120");

        field.TextBox.Focus();
        Ui.Settle();
        window.FocusElsewhere();
        window.Enter(field.TextBox, "120.0");
        window.Enter(field.TextBox, "100+20");

        commits.ShouldBeEmpty();
        field.TextBox.Text.ShouldBe("120");
    });

    [Fact]
    public Task Invalid_text_shows_a_message_and_commits_nothing_until_Escape_restores_the_value() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 5 });

        window.Enter(field.TextBox, "fast");

        commits.ShouldBeEmpty();
        field.IsValid.ShouldBeFalse();
        field.ValidationMessage.ShouldNotBeNull().ShouldContain("Not a number", Case.Sensitive);
        field.TextBox.Classes.ShouldContain("invalid");
        field.Value.ShouldBe(5);

        window.Press(Key.Escape);

        field.TextBox.Text.ShouldBe("5");
        field.IsValid.ShouldBeTrue();
        field.TextBox.Classes.ShouldNotContain("invalid");
        commits.ShouldBeEmpty();
    });

    [Fact]
    public Task A_typed_value_outside_the_range_is_refused_with_the_range_in_the_message() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 0.5, Minimum = 0, Maximum = 1 });

        window.Enter(field.TextBox, "2");

        commits.ShouldBeEmpty();
        field.ValidationMessage.ShouldNotBeNull().ShouldContain("from 0 to 1", Case.Sensitive);
    });

    [Fact]
    public Task Up_and_Down_step_by_Step_with_Shift_ten_times_and_Ctrl_or_Alt_a_tenth_each_committing() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 10, Step = 1 });
        field.TextBox.Focus();
        Ui.Settle();

        window.Press(Key.Up);
        window.Press(Key.Up, RawInputModifiers.Shift);
        window.Press(Key.Down, RawInputModifiers.Control);
        window.Press(Key.Down, RawInputModifiers.Alt);

        commits.ConvertAll(c => c.Value).ShouldBe([11, 21, 20.9, 20.8]);
        field.TextBox.Text.ShouldBe("20.8");
    });

    [Fact]
    public Task Stepping_clamps_to_the_range() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 0.95, Minimum = 0, Maximum = 1, Step = 0.1 });
        field.TextBox.Focus();
        Ui.Settle();

        window.Press(Key.Up);
        window.Press(Key.Up);

        commits.ConvertAll(c => c.Value).ShouldBe([1]);
    });

    [Fact]
    public Task The_mouse_wheel_steps_only_while_the_field_has_the_focus() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 3 });

        window.Wheel(field.TextBox, 1);
        commits.ShouldBeEmpty();

        field.TextBox.Focus();
        Ui.Settle();
        window.Wheel(field.TextBox, 1);
        window.Wheel(field.TextBox, -1);
        window.Wheel(field.TextBox, -1);

        commits.ConvertAll(c => c.Value).ShouldBe([4, 3, 2]);
    });

    [Fact]
    public Task Dragging_the_handle_previews_while_moving_and_commits_once_on_release() => Headless.Run(() =>
    {
        var (field, window, commits, previews) = Show(new NumberField { Value = 100, Label = "X" });

        window.Drag(field.Handle, 20);

        previews.Count.ShouldBeGreaterThan(1);
        commits.Count.ShouldBe(1);
        commits[0].Value.ShouldBe(120);
        field.Value.ShouldBe(120);
        field.TextBox.Text.ShouldBe("120");
    });

    [Theory]
    [InlineData(RawInputModifiers.Shift, 300)]
    [InlineData(RawInputModifiers.Control, 102)]
    [InlineData(RawInputModifiers.Alt, 102)]
    public Task Dragging_with_a_modifier_scales_the_scrub(RawInputModifiers modifier, double expected) => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 100, Label = "X" });

        window.Drag(field.Handle, 20, modifiers: modifier);

        commits.ConvertAll(c => c.Value).ShouldBe([expected]);
    });

    [Fact]
    public Task Dragging_clamps_to_the_range_and_a_drag_back_to_the_start_commits_nothing() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 0.5, Minimum = 0, Maximum = 1, Step = 0.01, Label = "A" });

        window.Drag(field.Handle, 200);
        commits.ConvertAll(c => c.Value).ShouldBe([1]);

        commits.Clear();
        window.Drag(field.Handle, 0.5);
        commits.ShouldBeEmpty();
    });

    [Fact]
    public Task Setting_Value_shows_it_without_any_event_and_keeps_the_typed_text_when_unchanged() => Headless.Run(() =>
    {
        var (field, window, commits, previews) = Show(new NumberField { Value = 1 });

        field.Value = 2.5;
        field.TextBox.Text.ShouldBe("2.5");

        window.Type(field.TextBox, "2.5*");
        field.Value = 2.5;
        field.TextBox.Text.ShouldBe("2.5*");

        commits.ShouldBeEmpty();
        previews.ShouldBeEmpty();
    });

    [Fact]
    public Task A_known_suffix_is_reported_with_the_number_even_when_the_number_is_unchanged() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 16, Suffixes = ["px", "rem"] });

        window.Enter(field.TextBox, "16 REM");

        commits.Count.ShouldBe(1);
        commits[0].Value.ShouldBe(16);
        commits[0].Suffix.ShouldBe("rem");
        field.TextBox.Text.ShouldBe("16");
    });

    [Fact]
    public Task A_field_that_allows_none_takes_the_word_none_or_an_empty_box() => Headless.Run(() =>
    {
        var (field, window, commits, _) = Show(new NumberField { Value = 0.25, AllowNone = true });

        window.Enter(field.TextBox, "none");
        window.Enter(field.TextBox, "0.5");
        window.Enter(field.TextBox, string.Empty);

        commits.ConvertAll(c => c.IsNone).ShouldBe([true, false, true]);
        commits[1].Value.ShouldBe(0.5);
        field.IsNone.ShouldBeTrue();
    });

    [Fact]
    public Task The_box_is_named_for_screen_readers_and_both_parts_have_tooltips() => Headless.Run(() =>
    {
        var (field, _, _, _) = Show(new NumberField { Value = 1, Label = "X", AccessibleName = "Offset X" });

        Avalonia.Automation.AutomationProperties.GetName(field.TextBox).ShouldBe("Offset X");
        ToolTip.GetTip(field.TextBox).ShouldNotBeNull();
        ToolTip.GetTip(field.Handle).ShouldNotBeNull();
    });
}

using System;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>
/// The <c>color</c> editor: srgb colors through a picker, a hex box, an opacity field and component fields; other spaces
/// through component fields named for the space, never silently converted.
/// </summary>
public sealed class ColorEditorTests
{
    private static (ColorEditor Editor, EditorEvents Events, Window Window) Show(string sample, bool byteChannels = true)
    {
        ColorEditor.ByteChannels = byteChannels;
        var editor = new ColorEditor(Samples.Get<TokenColor>(sample));
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor));
    }

    [Fact]
    public Task Typing_a_hex_color_commits_srgb_components_and_keeps_the_alpha_and_the_hex_fallback_in_step() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");
        var hex = editor.Part<TextBox>("HexBox");
        hex.Text.ShouldBe("#FF8000");

        window.Enter(hex, "#3366CC");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, 0.2, 0.4, 0.8, 1, "#3366cc")]);
        hex.Text.ShouldBe("#3366CC");
    });

    [Fact]
    public Task Eight_hex_digits_set_the_alpha_too() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("colorAlpha");

        window.Enter(editor.Part<TextBox>("HexBox"), "33669980");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, 0.2, 0.4, 0.6, 0.502)]);
        editor.Part<NumberField>("AlphaField").TextBox.Text.ShouldBe("50.2");
    });

    [Fact]
    public Task Retyping_the_shown_hex_in_any_form_commits_nothing() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");

        window.Enter(editor.Part<TextBox>("HexBox"), "ff8000");
        window.Enter(editor.Part<TextBox>("HexBox"), " #Ff8000 ");
        window.Enter(editor.Part<TextBox>("HexBox"), "#FF8000FF");

        events.Commits.ShouldBeEmpty();
    });

    [Fact]
    public Task An_invalid_hex_says_why_and_commits_nothing() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");

        window.Enter(editor.Part<TextBox>("HexBox"), "#12345");

        events.Commits.ShouldBeEmpty();
        editor.IsValid.ShouldBeFalse();
        editor.ValidationMessage.ShouldNotBeNull().ShouldContain("hex", Case.Sensitive);
        editor.Part<TextBox>("HexBox").Classes.ShouldContain("invalid");

        window.Press(Avalonia.Input.Key.Escape);
        editor.IsValid.ShouldBeTrue();
        editor.Part<TextBox>("HexBox").Text.ShouldBe("#FF8000");
    });

    [Fact]
    public Task The_opacity_field_takes_a_percentage() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");

        window.Enter(editor.Part<NumberField>("AlphaField").TextBox, "40%");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, 1, 0.5, 0, 0.4, "#ff8000")]);
    });

    [Fact]
    public Task A_component_field_in_the_0_to_1_scale_commits_the_exact_component() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color", byteChannels: false);
        editor.Part<NumberField>("Component0Field").Label.ShouldBe("R");

        window.Enter(editor.Part<NumberField>("Component0Field").TextBox, "0.25");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, 0.25, 0.5, 0, 1, "#408000")]);
    });

    [Fact]
    public Task A_color_written_as_hex_stores_a_0_to_1_entry_as_the_nearest_whole_byte() => Headless.Run(() =>
    {
        ColorEditor.ByteChannels = false;
        var editor = new ColorEditor(new TokenColor(TokenColorSpace.Srgb, 156 / 255d, 6 / 255d, 6 / 255d)) { WrittenAsHex = true };
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<NumberField>("Component0Field").TextBox, "0.25");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, 64 / 255d, 6 / 255d, 6 / 255d)]);
    });

    [Fact]
    public Task Srgb_channels_show_as_0_to_255_by_default() => Headless.Run(() =>
    {
        var (editor, _, _) = Show("color");

        new[] { "Component0Field", "Component1Field", "Component2Field" }.Select(name => editor.Part<NumberField>(name).TextBox.Text)
            .ShouldBe(["255", "128", "0"]);
        editor.Part<NumberField>("Component0Field").Maximum.ShouldBe(255);
    });

    [Fact]
    public Task A_byte_entry_stores_the_byte_over_255_and_leaves_the_other_channels_exactly_as_written() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");

        window.Enter(editor.Part<NumberField>("Component0Field").TextBox, "200");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, Math.Round(200 / 255d, 4), 0.5, 0, 1, "#c88000")]);
    });

    [Fact]
    public Task Leaving_a_channel_that_shows_a_rounded_byte_writes_nothing() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");

        window.Enter(editor.Part<NumberField>("Component1Field").TextBox, "128");

        events.Commits.ShouldBeEmpty();
    });

    [Fact]
    public Task The_scale_button_switches_to_0_to_1_and_says_so() => Headless.Run(() =>
    {
        var (editor, _, window) = Show("color");
        var changes = 0;
        void Count(object? sender, EventArgs e) => changes++;
        ColorEditor.ByteChannelsChanged += Count;
        try
        {
            window.Click(editor.Part<Button>("ChannelScaleButton"));
        }
        finally
        {
            ColorEditor.ByteChannelsChanged -= Count;
        }

        ColorEditor.ByteChannels.ShouldBeFalse();
        changes.ShouldBe(1);
        editor.Part<NumberField>("Component1Field").TextBox.Text.ShouldBe("0.5");
        editor.Part<NumberField>("Component1Field").Maximum.ShouldBe(1);
    });

    [Fact]
    public Task Other_color_spaces_keep_their_own_ranges_and_no_scale_button() => Headless.Run(() =>
    {
        var (editor, _, _) = Show("colorOklch");

        editor.Part<NumberField>("Component0Field").TextBox.Text.ShouldBe("0.7");
        editor.Part<Button>("ChannelScaleButton").IsVisible.ShouldBeFalse();
    });

    [Fact]
    public Task The_picker_previews_while_open_and_commits_once_when_it_closes() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("color");

        window.Click(editor.Part<Button>("SwatchButton"));
        editor.PickerFlyout.IsOpen.ShouldBeTrue();
        editor.Picker.Color.ShouldBe(Color.FromRgb(255, 128, 0));
        editor.Picker.Color = Color.FromRgb(0, 64, 255);
        Ui.Settle();
        editor.Picker.Color = Color.FromRgb(0, 128, 255);
        Ui.Settle();

        events.Previews.Count.ShouldBeGreaterThan(0);
        events.Commits.ShouldBeEmpty();

        editor.PickerFlyout.Hide();
        Ui.Settle();

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Srgb, 0, 0.502, 1, 1, "#0080ff")]);
    });

    [Fact]
    public Task Opening_and_closing_the_picker_without_a_change_commits_nothing() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("colorAlpha");

        window.Click(editor.Part<Button>("SwatchButton"));
        editor.Picker.Color.A.ShouldBe((byte)128);
        editor.PickerFlyout.Hide();
        Ui.Settle();

        events.Commits.ShouldBeEmpty();
    });

    [Fact]
    public Task A_color_in_another_space_is_edited_in_that_space_with_its_component_names() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("colorOklch");

        editor.Part<TextBox>("HexBox").IsEffectivelyVisible.ShouldBeFalse();
        editor.Part<Button>("SwatchButton").Flyout.ShouldBeNull();
        editor.Part<TextBlock>("SpaceText").Text.ShouldBe("oklch");
        editor.Parts<NumberField>("Component0Field").Concat(editor.Parts<NumberField>("Component1Field")).Concat(editor.Parts<NumberField>("Component2Field"))
            .Select(f => f.Label).ShouldBe(["L", "C", "H"]);

        window.Enter(editor.Part<NumberField>("Component2Field").TextBox, "380");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Oklch, 0.7, 0.15, 20)]);
    });

    [Fact]
    public Task Converting_to_srgb_is_an_explicit_button_that_commits_the_libraries_conversion() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("colorOklch");
        Samples.Get<TokenColor>("colorOklch").TryToSrgbBytes(out var r, out var g, out var b, out _).ShouldBeTrue();

        window.Click(editor.Part<Button>("ConvertToSrgbButton"));

        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenColor>();
        committed.ColorSpace.ShouldBe(TokenColorSpace.Srgb);
        committed.TryToSrgbBytes(out var r2, out var g2, out var b2, out var a2).ShouldBeTrue();
        (r2, g2, b2, a2).ShouldBe((r, g, b, (byte)255));
        editor.Part<Button>("ConvertToSrgbButton").IsEffectivelyVisible.ShouldBeFalse();
    });

    [Fact]
    public Task A_none_component_shows_empty_and_a_typed_number_replaces_it() => Headless.Run(() =>
    {
        var (editor, events, window) = Show("colorNone");
        var hue = editor.Part<NumberField>("Component0Field");
        hue.IsNone.ShouldBeTrue();
        hue.TextBox.Text.ShouldBeNullOrEmpty();

        window.Enter(hue.TextBox, "120");

        events.Commits.ShouldBe([new TokenColor(TokenColorSpace.Hsl, 120, 0, 100)]);
    });

    [Fact]
    public Task The_swatch_and_boxes_are_named_for_screen_readers() => Headless.Run(() =>
    {
        var (editor, _, _) = Show("color");

        AutomationProperties.GetName(editor.Part<Button>("SwatchButton")).ShouldNotBeNullOrWhiteSpace();
        AutomationProperties.GetName(editor.Part<TextBox>("HexBox")).ShouldNotBeNullOrWhiteSpace();
        AutomationProperties.GetName(editor.Part<NumberField>("AlphaField").TextBox).ShouldNotBeNullOrWhiteSpace();
    });
}

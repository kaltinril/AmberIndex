namespace AmberIndex.Editor.ValueEditors;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The <c>color</c> editor. An <c>srgb</c> color is edited through a swatch that opens Avalonia's color picker (with
/// alpha), a hex box (<c>#RRGGBB</c> or <c>#RRGGBBAA</c>), an opacity percentage and the three components. A color in
/// another space is edited through its components, named and ranged for that space; it is never converted unless the
/// person asks with the Convert to sRGB button, and its swatch shows the library's sRGB conversion.
/// </summary>
/// <remarks>
/// A channel set from the picker or the hex box is stored as its 8-bit value over 255, rounded to four decimals (which
/// reads back as the same byte), or exactly the byte over 255 when the token is written as a hex string. A hex fallback (<c>hex</c>) the color has is kept in step with every change, in the
/// letter case it was written in; a color without one gets none.
/// </remarks>
public sealed class ColorEditor : ValueEditor<TokenColor>
{
    private static readonly Geometry ConvertIcon = StreamGeometry.Parse("M4 12a8 8 0 0 1 13.7-5.6 M20 12a8 8 0 0 1-13.7 5.6 M18 3v4h-4 M6 21v-4h4");

    private readonly ColorSwatch swatch;
    private readonly Button swatchButton;
    private readonly TextBox hexBox;
    private readonly NumberField alpha;
    private readonly NumberField[] components = new NumberField[3];
    private readonly Grid componentRow;
    private readonly TextBlock spaceText;
    private readonly Grid conversionRow;
    private readonly TextBlock conversionText;
    private bool compact;
    private bool syncingPicker;
    private Color pickerStart;
    private TokenColorSpace? shownSpace;
    private bool shownBytes;
    private readonly Button scaleButton;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public ColorEditor(TokenColor value)
        : base(value)
    {
        swatch = new ColorSwatch { Width = 64, Height = 30 };
        swatchButton = new Button { Name = "SwatchButton", Classes = { "ve-swatch" }, Content = swatch };
        Picker = new ColorView
        {
            Name = "ColorPicker",
            IsAlphaEnabled = true,
            IsAlphaVisible = true,
            IsAccentColorsVisible = false,
            IsColorPaletteVisible = true,
        };
        Picker.ColorChanged += OnPickerColorChanged;
        PickerFlyout = new Flyout { Content = Picker, Placement = PlacementMode.BottomEdgeAlignedLeft };
        PickerFlyout.Opening += (_, _) => OpenPicker();
        PickerFlyout.Closed += (_, _) => ClosePicker();

        hexBox = new TextBox { Name = "HexBox", Classes = { "mono" }, Width = 104 };
        EditorUi.Describe(hexBox, "Hex color: #RRGGBB, or #RRGGBBAA with opacity");
        hexBox.AddHandler(KeyDownEvent, OnHexKeyDown, RoutingStrategies.Tunnel);
        hexBox.LostFocus += (_, _) => CommitHex();

        alpha = Track(new NumberField { Name = "AlphaField", Label = "A", Unit = "%", AccessibleName = "Opacity", Minimum = 0, Maximum = 100, Step = 1, DragStep = 0.5, Suffixes = ["%"] });
        alpha.ValueCommitted += (_, e) => TryCommit(() => With(alpha: Math.Round(e.Value / 100, 12)));
        alpha.ValuePreview += (_, e) => TryPreview(() => With(alpha: Math.Round(e.Value / 100, 12)));

        spaceText = new TextBlock { Name = "SpaceText" };
        var spacePill = new Border { Classes = { "ve-pill" }, Child = spaceText, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(spacePill, "Color space (DTCG Color Module)");
        scaleButton = new Button { Name = "ChannelScaleButton", Classes = { "ve-scale" }, VerticalAlignment = VerticalAlignment.Center };
        scaleButton.Click += (_, _) => SwitchScale();
        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        badges.Children.Add(scaleButton);
        badges.Children.Add(spacePill);

        componentRow = new Grid { ColumnSpacing = 6 };
        for (var i = 0; i < components.Length; i++)
        {
            var index = i;
            var field = Track(new NumberField { Name = $"Component{i}Field", AllowNone = true });
            field.ValueCommitted += (_, e) => TryCommit(() => WithComponent(index, e));
            field.ValuePreview += (_, e) => TryPreview(() => WithComponent(index, e));
            components[i] = field;
            componentRow.ColumnDefinitions.Add(new ColumnDefinition(EditorUi.Star));
            Grid.SetColumn(field, i);
            componentRow.Children.Add(field);
        }

        conversionText = new TextBlock { Classes = { "ve-hint" }, VerticalAlignment = VerticalAlignment.Center };
        var convert = EditorUi.TextButton(
            "ConvertToSrgbButton",
            ConvertIcon,
            "Convert to sRGB",
            "Replace this color with its nearest sRGB color, 8 bits per channel (a color outside sRGB is gamut mapped), so the picker and the hex box can edit it");
        convert.Click += (_, _) => ConvertToSrgb();
        conversionRow = EditorUi.Row((conversionText, EditorUi.Star), (convert, EditorUi.Auto));

        var topRow = EditorUi.Row(
            (swatchButton, EditorUi.Auto),
            (hexBox, EditorUi.Auto),
            (alpha, EditorUi.Pixels(92)),
            (badges, EditorUi.Star));
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(topRow);
        panel.Children.Add(componentRow);
        panel.Children.Add(conversionRow);
        Body = panel;
        FormMaxWidth = 460;
        Show(value);
    }

    /// <summary>Raised when the user switches the channel scale with an editor's scale button (the view saves the choice).</summary>
    public static event EventHandler? ByteChannelsChanged;

    /// <summary>
    /// Gets or sets whether an <c>srgb</c> color's channels show as whole numbers 0 to 255 (the default, as game and UI
    /// tools show them) rather than 0 to 1. A channel typed as a byte is stored as the byte over 255, rounded to four
    /// decimals, so it reads back as the same byte; a channel the user does not change is never rewritten. The view sets it
    /// from the editor's settings; an editor shown afterwards uses it.
    /// </summary>
    public static bool ByteChannels { get; set; } = true;

    /// <inheritdoc/>
    public override string TokenType => "color";

    /// <summary>
    /// Gets or sets whether the token is written as a hex string (<c>"#9c0606"</c>). Then every channel an edit sets,
    /// from any control, is stored as a whole byte over 255, exactly, so the library keeps the token a hex string.
    /// </summary>
    public bool WrittenAsHex { get; set; }

    /// <summary>Gets or sets whether an <c>srgb</c> color hides its component fields (picker, hex and opacity only), for a color inside a composite.</summary>
    public bool IsCompact
    {
        get => compact;
        set
        {
            compact = value;
            Show(TypedValue);
        }
    }

    /// <summary>Gets the picker's flyout.</summary>
    internal Flyout PickerFlyout { get; }

    /// <summary>Gets the picker.</summary>
    internal ColorView Picker { get; }

    /// <summary>Returns the 8-bit sRGB form of <paramref name="color"/> for display, black when it cannot convert.</summary>
    internal static Color ToAvalonia(TokenColor color) =>
        color.TryToSrgbBytes(out var r, out var g, out var b, out var a) ? Color.FromArgb(a, r, g, b) : Colors.Black;

    private static double Channel(byte value) => Math.Round(value / 255d, 4);

    private bool IsSrgb => TypedValue.ColorSpace == TokenColorSpace.Srgb;

    private protected override void Show(TokenColor value)
    {
        var srgb = value.ColorSpace == TokenColorSpace.Srgb;
        var shown = ToAvalonia(value);
        swatch.Color = shown;
        spaceText.Text = ColorSpaces.Name(value.ColorSpace);

        var bytes = srgb && ByteChannels;
        if (shownSpace != value.ColorSpace || shownBytes != bytes)
        {
            shownSpace = value.ColorSpace;
            shownBytes = bytes;
            var meta = ColorSpaces.Components(value.ColorSpace);
            for (var i = 0; i < components.Length; i++)
            {
                var info = meta[i];
                components[i].Label = info.Label;
                components[i].AccessibleName = info.Name;
                components[i].Minimum = info.Minimum;
                components[i].Maximum = bytes ? 255 : info.Maximum;
                components[i].Step = bytes ? 1 : info.Step;
                components[i].DragStep = bytes ? 1 : info.DragStep;
            }
        }

        scaleButton.Content = bytes ? "0-255" : "0-1";
        scaleButton.IsVisible = srgb && !compact;
        EditorUi.Describe(scaleButton, bytes ? "Channels as 0 to 255: show them as 0 to 1" : "Channels as 0 to 1: show them as 0 to 255");
        for (var i = 0; i < components.Length; i++)
        {
            if (value.GetComponent(i) is { } component)
            {
                components[i].Value = bytes ? Math.Round(component * 255) : component;
            }
            else
            {
                components[i].IsNone = true;
            }
        }

        alpha.Value = Math.Round(value.Alpha * 100, 10);
        if (!HexBoxShows(shown))
        {
            hexBox.Text = HexColor.Format(shown.R, shown.G, shown.B, 255, uppercase: true);
        }

        hexBox.Classes.Set("invalid", false);
        hexBox.IsVisible = srgb;
        componentRow.IsVisible = !srgb || !compact;
        conversionRow.IsVisible = !srgb;
        conversionText.Text = srgb ? null : $"Edited in {ColorSpaces.Name(value.ColorSpace)}; the swatch shows the nearest sRGB color.";
        swatchButton.Flyout = srgb ? PickerFlyout : null;
        swatchButton.IsHitTestVisible = srgb;
        swatchButton.Focusable = srgb;
        var hex = HexColor.Format(shown.R, shown.G, shown.B, 255, uppercase: true);
        EditorUi.Describe(swatchButton, srgb ? $"Color {hex}: open the color picker" : $"Shown as the nearest sRGB color, {hex}");
    }

    // True when the hex box already holds text for this color's channels, so pushing the same value keeps what is typed.
    private bool HexBoxShows(Color color) =>
        HexColor.TryParse(hexBox.Text ?? string.Empty, out var typed) && typed.Red == color.R && typed.Green == color.G && typed.Blue == color.B;

    private TokenColor With(double? alpha = null) => Rebuild(TypedValue.ColorSpace, TypedValue.Component0, TypedValue.Component1, TypedValue.Component2, alpha ?? TypedValue.Alpha);

    private TokenColor WithComponent(int index, NumberFieldEventArgs e)
    {
        double? component = e.IsNone ? null
            : shownBytes ? Channel((byte)Math.Clamp(Math.Round(e.Value), 0, 255))
            : ColorSpaces.Components(TypedValue.ColorSpace)[index].IsHue ? ColorSpaces.WrapHue(e.Value) : e.Value;
        return Rebuild(
            TypedValue.ColorSpace,
            index == 0 ? component : TypedValue.Component0,
            index == 1 ? component : TypedValue.Component1,
            index == 2 ? component : TypedValue.Component2,
            TypedValue.Alpha);
    }

    private TokenColor FromBytes(byte r, byte g, byte b, double alphaValue) =>
        Rebuild(TokenColorSpace.Srgb, Channel(r), Channel(g), Channel(b), alphaValue);

    // Builds a color with the current hex fallback, if any, recomputed for it in the fallback's letter case.
    private TokenColor Rebuild(TokenColorSpace space, double? c0, double? c1, double? c2, double alphaValue)
    {
        if (WrittenAsHex && space == TokenColorSpace.Srgb)
        {
            (c0, c1, c2, alphaValue) = (ToByte(c0), ToByte(c1), ToByte(c2), ToByte(alphaValue) ?? alphaValue);
        }

        var color = new TokenColor(space, c0, c1, c2, alphaValue);
        if (TypedValue.Hex is not { } oldHex || !color.TryToSrgbBytes(out var r, out var g, out var b, out _))
        {
            return color;
        }

        var upper = oldHex.AsSpan(1).IndexOfAny("ABCDEF") >= 0;
        return new TokenColor(space, c0, c1, c2, alphaValue, HexColor.Format(r, g, b, 255, upper));
    }

    // A channel in 0 to 1 as the nearest whole byte over 255, exactly: the only channels a hex string holds.
    private static double? ToByte(double? channel) => channel is { } c && c >= 0 && c <= 1 ? Math.Round(c * 255) / 255 : channel;

    private void CommitHex()
    {
        if (!IsSrgb)
        {
            return;
        }

        var text = hexBox.Text ?? string.Empty;
        var shown = ToAvalonia(TypedValue);
        if (!HexColor.TryParse(text, out var typed))
        {
            hexBox.Classes.Set("invalid", true);
            SetProblem("Not a hex color: type #RRGGBB, or #RRGGBBAA to set the opacity too.");
            return;
        }

        hexBox.Classes.Set("invalid", false);
        var sameAlpha = typed.Alpha is not { } a || a == shown.A;
        if (typed.Red == shown.R && typed.Green == shown.G && typed.Blue == shown.B && sameAlpha)
        {
            SetProblem(null);
            hexBox.Text = HexColor.Format(shown.R, shown.G, shown.B, 255, uppercase: true);
            return;
        }

        TryCommit(() => FromBytes(typed.Red, typed.Green, typed.Blue, typed.Alpha is { } newAlpha ? Channel(newAlpha) : TypedValue.Alpha));
    }

    private void OnHexKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitHex();
            hexBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !HexBoxShowsCurrent())
        {
            var shown = ToAvalonia(TypedValue);
            hexBox.Text = HexColor.Format(shown.R, shown.G, shown.B, 255, uppercase: true);
            hexBox.Classes.Set("invalid", false);
            SetProblem(null);
            e.Handled = true;
        }
    }

    private bool HexBoxShowsCurrent() => IsValid && HexBoxShows(ToAvalonia(TypedValue));

    private void OpenPicker()
    {
        syncingPicker = true;
        pickerStart = ToAvalonia(TypedValue);
        Picker.Color = pickerStart;
        syncingPicker = false;
    }

    private void OnPickerColorChanged(object? sender, ColorChangedEventArgs e)
    {
        if (syncingPicker || !PickerFlyout.IsOpen)
        {
            return;
        }

        var color = e.NewColor;
        swatch.Color = color;
        TryPreview(() => FromBytes(color.R, color.G, color.B, color.A == pickerStart.A ? TypedValue.Alpha : Channel(color.A)));
    }

    private void ClosePicker()
    {
        var color = Picker.Color;
        if (color == pickerStart)
        {
            swatch.Color = ToAvalonia(TypedValue);
            return;
        }

        TryCommit(() => FromBytes(color.R, color.G, color.B, color.A == pickerStart.A ? TypedValue.Alpha : Channel(color.A)));
    }

    private void SwitchScale()
    {
        ByteChannels = !ByteChannels;
        Show(TypedValue);
        ByteChannelsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ConvertToSrgb()
    {
        if (TypedValue.TryToSrgbBytes(out var r, out var g, out var b, out _))
        {
            TryCommit(() => FromBytes(r, g, b, TypedValue.Alpha));
        }
    }
}

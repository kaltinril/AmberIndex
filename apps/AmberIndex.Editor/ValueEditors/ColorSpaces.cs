namespace AmberIndex.Editor.ValueEditors;

using System;

/// <summary>A color component as the editor shows it: its short label, its name, its range and its steps.</summary>
internal readonly record struct ColorComponent(string Label, string Name, double Minimum, double Maximum, double Step, double DragStep, bool IsHue);

/// <summary>The DTCG Color Module 2025.10's spaces: their <c>colorSpace</c> names and their components' names and ranges (Color Module 4.2).</summary>
internal static class ColorSpaces
{
    private static readonly ColorComponent[] Rgb = [Unit("R", "Red"), Unit("G", "Green"), Unit("B", "Blue")];
    private static readonly ColorComponent[] Xyz = [Unit("X", "X"), Unit("Y", "Y"), Unit("Z", "Z")];
    private static readonly ColorComponent HueComponent = new("H", "Hue", double.NegativeInfinity, double.PositiveInfinity, 1, 1, true);

    /// <summary>Returns the <c>colorSpace</c> string of <paramref name="space"/>.</summary>
    public static string Name(TokenColorSpace space) => space switch
    {
        TokenColorSpace.Srgb => "srgb",
        TokenColorSpace.SrgbLinear => "srgb-linear",
        TokenColorSpace.Hsl => "hsl",
        TokenColorSpace.Hwb => "hwb",
        TokenColorSpace.Lab => "lab",
        TokenColorSpace.Lch => "lch",
        TokenColorSpace.Oklab => "oklab",
        TokenColorSpace.Oklch => "oklch",
        TokenColorSpace.DisplayP3 => "display-p3",
        TokenColorSpace.A98Rgb => "a98-rgb",
        TokenColorSpace.ProphotoRgb => "prophoto-rgb",
        TokenColorSpace.Rec2020 => "rec2020",
        TokenColorSpace.XyzD65 => "xyz-d65",
        TokenColorSpace.XyzD50 => "xyz-d50",
        _ => throw new ArgumentOutOfRangeException(nameof(space), space, "Not a color space of the DTCG Color Module."),
    };

    /// <summary>Returns the three components of <paramref name="space"/>, in the space's order.</summary>
    public static ColorComponent[] Components(TokenColorSpace space) => space switch
    {
        TokenColorSpace.Hsl => [HueComponent, Percent("S", "Saturation"), Percent("L", "Lightness")],
        TokenColorSpace.Hwb => [HueComponent, Percent("W", "Whiteness"), Percent("B", "Blackness")],
        TokenColorSpace.Lab => [Percent("L", "Lightness"), Axis("a", "a axis (green to red)", 1), Axis("b", "b axis (blue to yellow)", 1)],
        TokenColorSpace.Lch => [Percent("L", "Lightness"), Chroma(1), HueComponent],
        TokenColorSpace.Oklab => [Unit("L", "Lightness"), Axis("a", "a axis (green to red)", 0.01), Axis("b", "b axis (blue to yellow)", 0.01)],
        TokenColorSpace.Oklch => [Unit("L", "Lightness"), Chroma(0.01), HueComponent],
        TokenColorSpace.XyzD65 or TokenColorSpace.XyzD50 => Xyz,
        _ => Rgb,
    };

    /// <summary>Returns <paramref name="hue"/> in <c>[0, 360)</c>.</summary>
    public static double WrapHue(double hue)
    {
        var wrapped = hue % 360;
        wrapped = wrapped < 0 ? wrapped + 360 : wrapped;
        return wrapped == 0 ? 0 : wrapped;
    }

    private static ColorComponent Unit(string label, string name) => new(label, name, 0, 1, 0.01, 0.005, false);

    private static ColorComponent Percent(string label, string name) => new(label, name, 0, 100, 1, 0.5, false);

    private static ColorComponent Axis(string label, string name, double step) => new(label, name, double.NegativeInfinity, double.PositiveInfinity, step, step / 2, false);

    private static ColorComponent Chroma(double step) => new("C", "Chroma", 0, double.PositiveInfinity, step, step / 2, false);
}

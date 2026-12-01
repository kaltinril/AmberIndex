using System;
using System.Text;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>color</c> value (spec 8.1, DTCG Color Module 2025.10 section 4): a color space, three components
/// in that space's order, an alpha and an optional <c>hex</c> fallback, exactly as the token file holds them.
/// <see cref="TryToSrgbBytes"/> converts from <c>srgb</c>, <c>srgb-linear</c> and <c>hsl</c>.
/// </summary>
/// <remarks>
/// <para>
/// A component is <see langword="null"/> where the file says <c>"none"</c> (Color Module 4.1.1.1: "not applicable or
/// not specified"), which is not the same as <c>0</c>. Each component lies in its space's range (Color Module 4.2):
/// <c>[0, 1]</c> for the RGB and XYZ spaces; for <c>hsl</c> and <c>hwb</c> a hue in <c>[0, 360)</c> then two values
/// in <c>[0, 100]</c>; for <c>lab</c> and <c>lch</c> a lightness in <c>[0, 100]</c>; for <c>oklab</c> and
/// <c>oklch</c> a lightness in <c>[0, 1]</c>; chroma (<c>lch</c>, <c>oklch</c>) at least <c>0</c> and their hue in
/// <c>[0, 360)</c>; the <c>a</c> and <c>b</c> axes are unbounded. Ranges are checked on the nearest
/// <see cref="double"/> to the number in the file (conformance matrix A30), so a lexeme a hair past a bound that
/// rounds onto it is accepted.
/// </para>
/// <para>
/// Every color space of the Color Module 2025.10 has three components, so <see cref="ComponentCount"/> is 3 today. A
/// later Color Module may add spaces with another count; read components through <see cref="ComponentCount"/> and
/// <see cref="GetComponent"/> to be ready for them.
/// </para>
/// <para>
/// Equality compares every member; <see cref="Hex"/> ordinally, as written. <c>default(TokenColor)</c> is
/// <c>srgb</c> with every component <c>none</c> and an alpha of <c>0</c>.
/// </para>
/// </remarks>
public readonly struct TokenColor : IEquatable<TokenColor>
{
    /// <summary>Creates a color.</summary>
    /// <param name="colorSpace">The color space.</param>
    /// <param name="component0">The first component, or <see langword="null"/> for <c>none</c>.</param>
    /// <param name="component1">The second component, or <see langword="null"/> for <c>none</c>.</param>
    /// <param name="component2">The third component, or <see langword="null"/> for <c>none</c>.</param>
    /// <param name="alpha">The opacity, from 0 (transparent) to 1 (opaque).</param>
    /// <param name="hex">An optional fallback in 6-digit CSS hex notation, such as <c>#ff00ff</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="colorSpace"/> is not defined, a component is outside its space's range or not finite, or
    /// <paramref name="alpha"/> is outside <c>[0, 1]</c>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="hex"/> is not <c>#</c> followed by six hex digits.</exception>
    public TokenColor(TokenColorSpace colorSpace, double? component0, double? component1, double? component2, double alpha = 1, string? hex = null)
    {
        if (colorSpace < TokenColorSpace.Srgb || colorSpace > TokenColorSpace.XyzD50)
        {
            throw new ArgumentOutOfRangeException(nameof(colorSpace), colorSpace, "Not a color space of the DTCG Color Module.");
        }

        CheckComponent(colorSpace, 0, component0, nameof(component0));
        CheckComponent(colorSpace, 1, component1, nameof(component1));
        CheckComponent(colorSpace, 2, component2, nameof(component2));
        if (!IsAlphaInRange(alpha))
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "Alpha must be a number from 0 to 1.");
        }

        if (hex is not null && !IsHex6(hex))
        {
            throw new ArgumentException("A hex fallback must be # followed by six hex digits (Color Module 4.1).", nameof(hex));
        }

        ColorSpace = colorSpace;
        Component0 = component0;
        Component1 = component1;
        Component2 = component2;
        Alpha = alpha;
        Hex = hex;
    }

    /// <summary>Gets the color space.</summary>
    public TokenColorSpace ColorSpace { get; }

    /// <summary>Gets the first component (red, hue, lightness or X, by space), or <see langword="null"/> for <c>none</c>.</summary>
    public double? Component0 { get; }

    /// <summary>Gets the second component, or <see langword="null"/> for <c>none</c>.</summary>
    public double? Component1 { get; }

    /// <summary>Gets the third component, or <see langword="null"/> for <c>none</c>.</summary>
    public double? Component2 { get; }

    /// <summary>Gets the opacity, from 0 to 1; 1 when the file has no <c>alpha</c>.</summary>
    public double Alpha { get; }

    /// <summary>Gets the 6-digit hex fallback as written, or <see langword="null"/> when the file has none.</summary>
    public string? Hex { get; }

    /// <summary>Gets the number of components in <see cref="ColorSpace"/>: 3 for every space of the Color Module 2025.10.</summary>
    public int ComponentCount => 3;

    /// <summary>Returns a component by position, in the space's order.</summary>
    /// <param name="index">The position, from 0 to <see cref="ComponentCount"/> minus 1.</param>
    /// <returns>The component, or <see langword="null"/> for <c>none</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a component position.</exception>
    public double? GetComponent(int index) => index switch
    {
        0 => Component0,
        1 => Component1,
        2 => Component2,
        _ => throw new ArgumentOutOfRangeException(nameof(index), index, "The color space has no component at this position."),
    };

    /// <summary>
    /// Converts the color to 8-bit sRGB channels for game use: each sRGB channel and <see cref="Alpha"/> times 255,
    /// rounded to the nearest byte with halves away from zero, and a <c>none</c> component read as 0 (CSS Color 4,
    /// missing components in a conversion). <c>srgb</c>, <c>srgb-linear</c> and <c>hsl</c> convert, by the CSS Color 4
    /// formulas; every other space returns false.
    /// </summary>
    /// <remarks>
    /// The three spaces that convert are always inside the sRGB gamut for components in their Color Module 4.2 ranges,
    /// so nothing is clipped. Spaces wider than sRGB do not convert, because converting them needs a gamut rule the
    /// Color Module leaves open (section 5). The result is the same on every target framework. The <see cref="Hex"/>
    /// fallback is never used.
    /// </remarks>
    /// <param name="red">The red channel, or 0 when the method returns false.</param>
    /// <param name="green">The green channel, or 0 when the method returns false.</param>
    /// <param name="blue">The blue channel, or 0 when the method returns false.</param>
    /// <param name="alpha">The alpha channel, 255 for opaque, or 0 when the method returns false.</param>
    /// <returns>False when <see cref="ColorSpace"/> has no conversion to sRGB.</returns>
    public bool TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha)
    {
        switch (ColorSpace)
        {
            case TokenColorSpace.Srgb:
                red = ToByte(Component0 ?? 0);
                green = ToByte(Component1 ?? 0);
                blue = ToByte(Component2 ?? 0);
                break;
            case TokenColorSpace.SrgbLinear:
                red = LinearToByte(Component0 ?? 0);
                green = LinearToByte(Component1 ?? 0);
                blue = LinearToByte(Component2 ?? 0);
                break;
            case TokenColorSpace.Hsl:
                var hue = Component0 ?? 0;
                var lightness = (Component2 ?? 0) / 100;
                var chroma = (Component1 ?? 0) / 100 * Math.Min(lightness, 1 - lightness);
                red = ToByte(HslChannel(0, hue, lightness, chroma));
                green = ToByte(HslChannel(8, hue, lightness, chroma));
                blue = ToByte(HslChannel(4, hue, lightness, chroma));
                break;
            default:
                red = green = blue = alpha = 0;
                return false;
        }

        alpha = ToByte(Alpha);
        return true;
    }

    /// <summary>Compares two colors; see <see cref="Equals(TokenColor)"/>.</summary>
    /// <param name="left">The first color.</param>
    /// <param name="right">The second color.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public static bool operator ==(TokenColor left, TokenColor right) => left.Equals(right);

    /// <summary>Compares two colors; see <see cref="Equals(TokenColor)"/>.</summary>
    /// <param name="left">The first color.</param>
    /// <param name="right">The second color.</param>
    /// <returns><see langword="true"/> if any member differs.</returns>
    public static bool operator !=(TokenColor left, TokenColor right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same space, components, alpha and hex (ordinal).</summary>
    /// <param name="other">The color to compare with.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public bool Equals(TokenColor other) =>
        ColorSpace == other.ColorSpace
        && Component0.Equals(other.Component0)
        && Component1.Equals(other.Component1)
        && Component2.Equals(other.Component2)
        && Alpha.Equals(other.Alpha)
        && string.Equals(Hex, other.Hex, StringComparison.Ordinal);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenColor"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenColor"/> with equal members.</returns>
    public override bool Equals(object? obj) => obj is TokenColor other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenColor)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ColorSpace);
        hash.Add(Component0 is { } c0 ? ValueChecks.HashableZero(c0) : (double?)null);
        hash.Add(Component1 is { } c1 ? ValueChecks.HashableZero(c1) : (double?)null);
        hash.Add(Component2 is { } c2 ? ValueChecks.HashableZero(c2) : (double?)null);
        hash.Add(ValueChecks.HashableZero(Alpha));
        hash.Add(Hex, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Returns a short description for display and debugging, such as <c>srgb(1 0 0.5)</c>,
    /// <c>display-p3(1 0.5 0 / 0.25)</c> or <c>hsl(none 0 100) #ffffff</c>. It is not CSS or JSON.
    /// </summary>
    /// <returns>The color as text.</returns>
    public override string ToString()
    {
        var text = new StringBuilder(SpaceName(ColorSpace)).Append('(');
        AppendComponent(text, Component0).Append(' ');
        AppendComponent(text, Component1).Append(' ');
        AppendComponent(text, Component2);
        if (Alpha != 1)
        {
            text.Append(" / ").Append(JsonNumber.FormatDouble(Alpha));
        }

        text.Append(')');
        if (Hex is not null)
        {
            text.Append(' ').Append(Hex);
        }

        return text.ToString();
    }

    /// <summary>Returns the <c>colorSpace</c> string the Color Module defines for <paramref name="space"/>.</summary>
    internal static string SpaceName(TokenColorSpace space) => space switch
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

    /// <summary>Returns whether a finite <paramref name="value"/> is in range for component <paramref name="index"/> (0 to 2) of <paramref name="space"/>.</summary>
    internal static bool IsComponentInRange(TokenColorSpace space, int index, double value)
    {
        switch (space)
        {
            case TokenColorSpace.Hsl or TokenColorSpace.Hwb:
                return index == 0 ? IsHue(value) : value is >= 0 and <= 100;
            case TokenColorSpace.Lab:
                return index != 0 || value is >= 0 and <= 100;
            case TokenColorSpace.Lch:
                return index switch { 0 => value is >= 0 and <= 100, 1 => value >= 0, _ => IsHue(value) };
            case TokenColorSpace.Oklab:
                return index != 0 || value is >= 0 and <= 1;
            case TokenColorSpace.Oklch:
                return index switch { 0 => value is >= 0 and <= 1, 1 => value >= 0, _ => IsHue(value) };
            default:
                return value is >= 0 and <= 1;
        }
    }

    /// <summary>Returns whether <paramref name="alpha"/> is in <c>[0, 1]</c>.</summary>
    internal static bool IsAlphaInRange(double alpha) => alpha is >= 0 and <= 1;

    // A channel in [0, 1] to a byte; the range is the constructor's check (an hsl channel may miss it by a rounding error).
    private static byte ToByte(double channel) => (byte)Math.Round(channel * 255, MidpointRounding.AwayFromZero);

    // CSS Color 4 gam_sRGB, then ToByte. Above the linear segment the encoding is linear^(1/2.4), and the byte is found
    // by comparing linear^5 with each rounding boundary's linear^12 (2.4 = 12/5) in multiplications only: Math.Pow can
    // differ in its last digit between runtimes, which could move a rounding and break same-on-every-target.
    private static byte LinearToByte(double linear)
    {
        if (linear <= 0.0031308)
        {
            return ToByte(12.92 * linear);
        }

        var square = linear * linear;
        var power5 = square * square * linear;
        var low = 10; // the encoding of 0.0031308 is 0.04045, 10.3 after times 255
        var high = 255;
        while (low < high)
        {
            var candidate = (low + high + 1) / 2;
            var boundary = (((candidate - 0.5) / 255) + 0.055) / 1.055;
            var boundary2 = boundary * boundary;
            var boundary4 = boundary2 * boundary2;
            if (power5 >= boundary4 * boundary4 * boundary4)
            {
                low = candidate;
            }
            else
            {
                high = candidate - 1;
            }
        }

        return (byte)low;
    }

    // CSS Color 4 hslToRgb's f(n), for hue in degrees and lightness in [0, 1]; chroma is saturation * min(l, 1 - l).
    private static double HslChannel(int n, double hue, double lightness, double chroma)
    {
        var k = (n + (hue / 30)) % 12;
        return lightness - (chroma * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)));
    }

    /// <summary>Returns whether <paramref name="text"/> is <c>#</c> followed by exactly six hex digits, either case.</summary>
    internal static bool IsHex6(string text)
    {
        if (text.Length != 7 || text[0] != '#')
        {
            return false;
        }

        for (var i = 1; i < 7; i++)
        {
            if (HexDigit(text[i]) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the value of hex digit <paramref name="c"/>, or -1.</summary>
    internal static int HexDigit(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };

    private static bool IsHue(double value) => value is >= 0 and < 360;

    private static void CheckComponent(TokenColorSpace space, int index, double? component, string parameterName)
    {
        if (component is { } value && (!ValueChecks.IsFinite(value) || !IsComponentInRange(space, index, value)))
        {
            throw new ArgumentOutOfRangeException(parameterName, value, "The component is outside the range its color space defines (Color Module 4.2).");
        }
    }

    private static StringBuilder AppendComponent(StringBuilder text, double? component) =>
        text.Append(component is { } value ? JsonNumber.FormatDouble(value) : "none");
}

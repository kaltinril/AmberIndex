using System;
using System.Text;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>color</c> value (spec 8.1, DTCG Color Module 2025.10 section 4): a color space, three components
/// in that space's order, an alpha and an optional <c>hex</c> fallback, exactly as the token file holds them.
/// <see cref="TryToSrgbBytes"/> converts it to 8-bit sRGB.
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
    /// missing components in a conversion). Every color space converts, by the CSS Color 4 formulas and matrices.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>srgb</c>, <c>srgb-linear</c>, <c>hsl</c> and <c>hwb</c> colors are always inside the sRGB gamut. A color of
    /// another space outside it is gamut mapped as CSS Color 4 section 14.2.2 defines: its OKLCh chroma is reduced by
    /// binary search, at constant lightness and hue, until the color is in gamut or its clipped form is within one
    /// just-noticeable difference (a deltaEOK of 0.02), and an OKLCh lightness of at least 1 or at most 0 is white or
    /// black. The result is the same on every target framework. The <see cref="Hex"/> fallback is never used.
    /// </para>
    /// <para>
    /// The method returns false only for a color whose conversion overflows <see cref="double"/>: a <c>lab</c> or
    /// <c>oklab</c> axis, or an <c>lch</c> or <c>oklch</c> chroma, far beyond any visible color (around 1e100 and up),
    /// which the Color Module leaves unbounded.
    /// </para>
    /// </remarks>
    /// <param name="red">The red channel, or 0 when the method returns false.</param>
    /// <param name="green">The green channel, or 0 when the method returns false.</param>
    /// <param name="blue">The blue channel, or 0 when the method returns false.</param>
    /// <param name="alpha">The alpha channel, 255 for opaque, or 0 when the method returns false.</param>
    /// <returns>False when the conversion overflows.</returns>
    public bool TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha) =>
        SrgbConversion.TryToSrgbBytes(this, out red, out green, out blue, out alpha);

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

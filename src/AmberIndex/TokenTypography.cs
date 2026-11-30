using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>typography</c> value (spec 9.8): a font family, a font size, a font weight, the spacing between
/// characters and the spacing between lines.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LineHeight"/> is a plain number that the spec says SHOULD be read as a multiplier of
/// <see cref="FontSize"/>; AmberIndex does not apply it.
/// </para>
/// <para>
/// Equality compares every member with its own type's equality, so as written: a <see cref="TokenFontFamily"/> written
/// as one string equals a one-element array, and a <see cref="TokenFontWeight"/> of <c>"bold"</c> is not
/// <c>700</c>. <c>default(TokenTypography)</c> has no font names and a weight of 0, which no file can hold.
/// </para>
/// </remarks>
public readonly struct TokenTypography : IEquatable<TokenTypography>
{
    /// <summary>Creates a typography value.</summary>
    /// <param name="fontFamily">The font family; at least one name.</param>
    /// <param name="fontSize">The font size.</param>
    /// <param name="fontWeight">The font weight, from 1 to 1000.</param>
    /// <param name="letterSpacing">The horizontal spacing between characters.</param>
    /// <param name="lineHeight">The vertical spacing between lines, a multiplier of <paramref name="fontSize"/>; any finite number.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="fontFamily"/> has no names, or <paramref name="fontWeight"/> is the default value of 0.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lineHeight"/> is NaN or infinite.</exception>
    public TokenTypography(TokenFontFamily fontFamily, TokenDimension fontSize, TokenFontWeight fontWeight, TokenDimension letterSpacing, double lineHeight)
    {
        if (fontFamily.Names.Count == 0)
        {
            throw new ArgumentException("A typography font family needs at least one name.", nameof(fontFamily));
        }

        if (!TokenFontWeight.IsInRange(fontWeight.Value))
        {
            throw new ArgumentException("A typography font weight must be from 1 to 1000 (spec 8.4).", nameof(fontWeight));
        }

        if (!ValueChecks.IsFinite(lineHeight))
        {
            throw new ArgumentOutOfRangeException(nameof(lineHeight), lineHeight, "A line height must be a finite number.");
        }

        FontFamily = fontFamily;
        FontSize = fontSize;
        FontWeight = fontWeight;
        LetterSpacing = letterSpacing;
        LineHeight = lineHeight;
    }

    /// <summary>Gets the font family.</summary>
    public TokenFontFamily FontFamily { get; }

    /// <summary>Gets the font size.</summary>
    public TokenDimension FontSize { get; }

    /// <summary>Gets the font weight.</summary>
    public TokenFontWeight FontWeight { get; }

    /// <summary>Gets the horizontal spacing between characters.</summary>
    public TokenDimension LetterSpacing { get; }

    /// <summary>Gets the vertical spacing between lines: a number the spec says SHOULD be read as a multiplier of <see cref="FontSize"/>.</summary>
    public double LineHeight { get; }

    /// <summary>Compares two typography values; see <see cref="Equals(TokenTypography)"/>.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public static bool operator ==(TokenTypography left, TokenTypography right) => left.Equals(right);

    /// <summary>Compares two typography values; see <see cref="Equals(TokenTypography)"/>.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> if any member differs.</returns>
    public static bool operator !=(TokenTypography left, TokenTypography right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same members.</summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public bool Equals(TokenTypography other) =>
        FontFamily.Equals(other.FontFamily)
        && FontSize.Equals(other.FontSize)
        && FontWeight.Equals(other.FontWeight)
        && LetterSpacing.Equals(other.LetterSpacing)
        && LineHeight.Equals(other.LineHeight);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenTypography"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenTypography"/> with equal members.</returns>
    public override bool Equals(object? obj) => obj is TokenTypography other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenTypography)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(FontFamily, FontSize, FontWeight, LetterSpacing, ValueChecks.HashableZero(LineHeight));

    /// <summary>
    /// Returns the weight, size, line height, family and letter spacing, such as
    /// <c>700 42px/1.2 Roboto, sans-serif; letterSpacing 0.1px</c>, for display; not CSS.
    /// </summary>
    /// <returns>The typography value as text.</returns>
    public override string ToString() =>
        FontWeight + " " + FontSize + "/" + JsonNumber.FormatDouble(LineHeight) + " " + FontFamily + "; letterSpacing " + LetterSpacing;
}

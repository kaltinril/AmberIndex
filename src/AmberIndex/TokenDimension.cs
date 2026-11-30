using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>dimension</c> value (spec 8.2): a number and a unit, <c>px</c> or <c>rem</c>, exactly as the
/// token file holds them. A <c>rem</c> value is never converted implicitly; <see cref="ToPixels"/> takes the base
/// size from the caller because the spec leaves it to the platform (8.2.1).
/// </summary>
/// <remarks>
/// Equality compares <see cref="Value"/> and <see cref="Unit"/> as written, so <c>16px</c> and <c>1rem</c> are not
/// equal, and <c>0</c> equals <c>-0</c>. <c>default(TokenDimension)</c> is <c>0px</c>.
/// </remarks>
public readonly struct TokenDimension : IEquatable<TokenDimension>
{
    /// <summary>Creates a dimension.</summary>
    /// <param name="value">The amount; any finite number, negative and fractional included.</param>
    /// <param name="unit">The unit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite, or <paramref name="unit"/> is not a defined unit.</exception>
    public TokenDimension(double value, TokenDimensionUnit unit)
    {
        if (!ValueChecks.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A dimension value must be a finite number.");
        }

        if (unit is not (TokenDimensionUnit.Px or TokenDimensionUnit.Rem))
        {
            throw new ArgumentOutOfRangeException(nameof(unit), unit, "A dimension unit must be px or rem (spec 8.2).");
        }

        Value = value;
        Unit = unit;
    }

    /// <summary>Gets the amount, the nearest <see cref="double"/> to the number in the file (<c>-0</c> keeps its sign).</summary>
    public double Value { get; }

    /// <summary>Gets the unit.</summary>
    public TokenDimensionUnit Unit { get; }

    /// <summary>Compares two dimensions; see <see cref="Equals(TokenDimension)"/>.</summary>
    /// <param name="left">The first dimension.</param>
    /// <param name="right">The second dimension.</param>
    /// <returns><see langword="true"/> if the value and unit are equal.</returns>
    public static bool operator ==(TokenDimension left, TokenDimension right) => left.Equals(right);

    /// <summary>Compares two dimensions; see <see cref="Equals(TokenDimension)"/>.</summary>
    /// <param name="left">The first dimension.</param>
    /// <param name="right">The second dimension.</param>
    /// <returns><see langword="true"/> if the value or unit differs.</returns>
    public static bool operator !=(TokenDimension left, TokenDimension right) => !left.Equals(right);

    /// <summary>
    /// Returns the size in pixels: <see cref="Value"/> for <c>px</c>, and <see cref="Value"/> times
    /// <paramref name="rootFontSizePixels"/> for <c>rem</c>.
    /// </summary>
    /// <param name="rootFontSizePixels">The size of 1 <c>rem</c> in pixels on the target platform (often 16).</param>
    /// <returns>The size in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rootFontSizePixels"/> is not a positive finite number.</exception>
    /// <exception cref="OverflowException">The size in pixels is beyond the finite <see cref="double"/> range.</exception>
    public double ToPixels(double rootFontSizePixels)
    {
        if (!ValueChecks.IsFinite(rootFontSizePixels) || rootFontSizePixels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rootFontSizePixels), rootFontSizePixels, "The root font size must be a positive finite number of pixels.");
        }

        var pixels = Unit == TokenDimensionUnit.Px ? Value : Value * rootFontSizePixels;
        return ValueChecks.IsFinite(pixels) ? pixels : throw new OverflowException("The size in pixels is too large for a double.");
    }

    /// <summary>Returns whether <paramref name="other"/> has the same value and unit.</summary>
    /// <param name="other">The dimension to compare with.</param>
    /// <returns><see langword="true"/> if the value and unit are equal.</returns>
    public bool Equals(TokenDimension other) => Value.Equals(other.Value) && Unit == other.Unit;

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenDimension"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenDimension"/> with the same value and unit.</returns>
    public override bool Equals(object? obj) => obj is TokenDimension other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenDimension)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(ValueChecks.HashableZero(Value), Unit);

    /// <summary>Returns the shortest round-trip number followed by the unit, such as <c>16px</c> or <c>1.5rem</c>.</summary>
    /// <returns>The dimension as text.</returns>
    public override string ToString() => JsonNumber.FormatDouble(Value) + (Unit == TokenDimensionUnit.Px ? "px" : "rem");
}

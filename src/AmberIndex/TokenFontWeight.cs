using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>fontWeight</c> value (spec 8.4): a number from 1 to 1000, fractional values included, written in the
/// file either as that number or as one of the spec's names (<c>bold</c> is 700).
/// </summary>
/// <remarks>
/// Equality compares <see cref="Value"/> only: a name is a spelling of its number in the spec's table, so
/// <c>"bold"</c> equals <c>700</c>. <c>default(TokenFontWeight)</c> has the value 0, which no file can hold.
/// </remarks>
public readonly struct TokenFontWeight : IEquatable<TokenFontWeight>
{
    /// <summary>Creates a numeric font weight.</summary>
    /// <param name="value">The weight, from 1 to 1000.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is outside <c>[1, 1000]</c> or not a number.</exception>
    public TokenFontWeight(double value)
    {
        if (!IsInRange(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A font weight must be a number from 1 to 1000 (spec 8.4).");
        }

        Value = value;
        Keyword = null;
    }

    // The parser's constructor for a name from the spec table; keyword is the table's own string instance.
    internal TokenFontWeight(double value, string keyword)
    {
        Value = value;
        Keyword = keyword;
    }

    /// <summary>Gets the weight, from 1 to 1000.</summary>
    public double Value { get; }

    /// <summary>Gets the spec name the file used (<c>semi-bold</c>), or <see langword="null"/> when it used a number.</summary>
    public string? Keyword { get; }

    /// <summary>Compares two font weights; see <see cref="Equals(TokenFontWeight)"/>.</summary>
    /// <param name="left">The first weight.</param>
    /// <param name="right">The second weight.</param>
    /// <returns><see langword="true"/> if the values are equal.</returns>
    public static bool operator ==(TokenFontWeight left, TokenFontWeight right) => left.Equals(right);

    /// <summary>Compares two font weights; see <see cref="Equals(TokenFontWeight)"/>.</summary>
    /// <param name="left">The first weight.</param>
    /// <param name="right">The second weight.</param>
    /// <returns><see langword="true"/> if the values differ.</returns>
    public static bool operator !=(TokenFontWeight left, TokenFontWeight right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same <see cref="Value"/>, whatever its <see cref="Keyword"/>.</summary>
    /// <param name="other">The weight to compare with.</param>
    /// <returns><see langword="true"/> if the values are equal.</returns>
    public bool Equals(TokenFontWeight other) => Value.Equals(other.Value);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenFontWeight"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenFontWeight"/> with the same value.</returns>
    public override bool Equals(object? obj) => obj is TokenFontWeight other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenFontWeight)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => Value.GetHashCode();

    /// <summary>Returns the name the file used, or else the shortest round-trip number.</summary>
    /// <returns>The weight as text.</returns>
    public override string ToString() => Keyword ?? JsonNumber.FormatDouble(Value);

    /// <summary>Returns whether <paramref name="value"/> is in <c>[1, 1000]</c>.</summary>
    internal static bool IsInRange(double value) => value is >= 1 and <= 1000;
}

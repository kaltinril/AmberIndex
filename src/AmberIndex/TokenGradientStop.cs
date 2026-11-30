using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// One stop of a <see cref="TokenGradient"/> (spec 9.7): a color and its position along the gradient's axis, from 0
/// (the start) to 1 (the end).
/// </summary>
/// <remarks>
/// A file's position outside [0, 1] "MUST be considered as if it were clamped" (9.7), so the parser holds the clamped
/// value: a file's <c>42</c> is <c>1</c> here and equals a stop written as <c>1</c>. The file's own number stays in
/// the raw text. Equality compares the color and the position; <c>0</c> equals <c>-0</c>.
/// <c>default(TokenGradientStop)</c> holds the default color at position 0.
/// </remarks>
public readonly struct TokenGradientStop : IEquatable<TokenGradientStop>
{
    /// <summary>Creates a gradient stop.</summary>
    /// <param name="color">The color at the stop.</param>
    /// <param name="position">The position along the gradient's axis, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside <c>[0, 1]</c> or not a number.</exception>
    public TokenGradientStop(TokenColor color, double position)
    {
        if (!IsPositionInRange(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "A gradient stop position must be a number from 0 to 1 (spec 9.7).");
        }

        Color = color;
        Position = position;
    }

    /// <summary>Gets the color at the stop.</summary>
    public TokenColor Color { get; }

    /// <summary>Gets the position along the gradient's axis, from 0 (the start) to 1 (the end).</summary>
    public double Position { get; }

    /// <summary>Compares two stops; see <see cref="Equals(TokenGradientStop)"/>.</summary>
    /// <param name="left">The first stop.</param>
    /// <param name="right">The second stop.</param>
    /// <returns><see langword="true"/> if the color and position are equal.</returns>
    public static bool operator ==(TokenGradientStop left, TokenGradientStop right) => left.Equals(right);

    /// <summary>Compares two stops; see <see cref="Equals(TokenGradientStop)"/>.</summary>
    /// <param name="left">The first stop.</param>
    /// <param name="right">The second stop.</param>
    /// <returns><see langword="true"/> if the color or position differs.</returns>
    public static bool operator !=(TokenGradientStop left, TokenGradientStop right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same color and position.</summary>
    /// <param name="other">The stop to compare with.</param>
    /// <returns><see langword="true"/> if the color and position are equal.</returns>
    public bool Equals(TokenGradientStop other) => Color.Equals(other.Color) && Position.Equals(other.Position);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenGradientStop"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenGradientStop"/> with the same color and position.</returns>
    public override bool Equals(object? obj) => obj is TokenGradientStop other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenGradientStop)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Color, ValueChecks.HashableZero(Position));

    /// <summary>Returns the color and the position, such as <c>srgb(0 0 1) 0.5</c>, for display; not CSS.</summary>
    /// <returns>The stop as text.</returns>
    public override string ToString() => Color + " " + JsonNumber.FormatDouble(Position);

    /// <summary>Returns <paramref name="position"/> clamped to <c>[0, 1]</c>, as spec 9.7 requires for a file's position.</summary>
    internal static double Clamp(double position) => position < 0 ? 0 : position > 1 ? 1 : position;

    private static bool IsPositionInRange(double position) => position is >= 0 and <= 1;
}

using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>cubicBezier</c> value (spec 8.6): the control points P1 and P2 of a timing curve from (0, 0) to
/// (1, 1), in the file's order <c>[P1x, P1y, P2x, P2y]</c>. The x coordinates lie in <c>[0, 1]</c>; the y
/// coordinates may be any number.
/// </summary>
/// <remarks>Equality compares the four coordinates. <c>default(TokenCubicBezier)</c> is <c>[0, 0, 0, 0]</c>.</remarks>
public readonly struct TokenCubicBezier : IEquatable<TokenCubicBezier>
{
    /// <summary>Creates a cubic Bezier curve.</summary>
    /// <param name="x1">P1x, from 0 to 1.</param>
    /// <param name="y1">P1y, any finite number.</param>
    /// <param name="x2">P2x, from 0 to 1.</param>
    /// <param name="y2">P2y, any finite number.</param>
    /// <exception cref="ArgumentOutOfRangeException">An x coordinate is outside <c>[0, 1]</c>, or a coordinate is NaN or infinite.</exception>
    public TokenCubicBezier(double x1, double y1, double x2, double y2)
    {
        CheckX(x1, nameof(x1));
        CheckY(y1, nameof(y1));
        CheckX(x2, nameof(x2));
        CheckY(y2, nameof(y2));
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
    }

    /// <summary>Gets P1x, from 0 to 1.</summary>
    public double X1 { get; }

    /// <summary>Gets P1y.</summary>
    public double Y1 { get; }

    /// <summary>Gets P2x, from 0 to 1.</summary>
    public double X2 { get; }

    /// <summary>Gets P2y.</summary>
    public double Y2 { get; }

    /// <summary>Compares two curves; see <see cref="Equals(TokenCubicBezier)"/>.</summary>
    /// <param name="left">The first curve.</param>
    /// <param name="right">The second curve.</param>
    /// <returns><see langword="true"/> if all four coordinates are equal.</returns>
    public static bool operator ==(TokenCubicBezier left, TokenCubicBezier right) => left.Equals(right);

    /// <summary>Compares two curves; see <see cref="Equals(TokenCubicBezier)"/>.</summary>
    /// <param name="left">The first curve.</param>
    /// <param name="right">The second curve.</param>
    /// <returns><see langword="true"/> if any coordinate differs.</returns>
    public static bool operator !=(TokenCubicBezier left, TokenCubicBezier right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same four coordinates.</summary>
    /// <param name="other">The curve to compare with.</param>
    /// <returns><see langword="true"/> if all four coordinates are equal.</returns>
    public bool Equals(TokenCubicBezier other) =>
        X1.Equals(other.X1) && Y1.Equals(other.Y1) && X2.Equals(other.X2) && Y2.Equals(other.Y2);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenCubicBezier"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenCubicBezier"/> with the same coordinates.</returns>
    public override bool Equals(object? obj) => obj is TokenCubicBezier other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenCubicBezier)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(ValueChecks.HashableZero(X1), ValueChecks.HashableZero(Y1), ValueChecks.HashableZero(X2), ValueChecks.HashableZero(Y2));

    /// <summary>Returns the four coordinates in file order, such as <c>[0.42, 0, 0.58, 1]</c>.</summary>
    /// <returns>The curve as text.</returns>
    public override string ToString() =>
        "[" + JsonNumber.FormatDouble(X1) + ", " + JsonNumber.FormatDouble(Y1) + ", " + JsonNumber.FormatDouble(X2) + ", " + JsonNumber.FormatDouble(Y2) + "]";

    /// <summary>Returns whether <paramref name="x"/> is in <c>[0, 1]</c>.</summary>
    internal static bool IsXInRange(double x) => x is >= 0 and <= 1;

    private static void CheckX(double x, string parameterName)
    {
        if (!IsXInRange(x))
        {
            throw new ArgumentOutOfRangeException(parameterName, x, "A cubic Bezier x coordinate must be from 0 to 1 (spec 8.6).");
        }
    }

    private static void CheckY(double y, string parameterName)
    {
        if (!ValueChecks.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(parameterName, y, "A cubic Bezier y coordinate must be a finite number.");
        }
    }
}

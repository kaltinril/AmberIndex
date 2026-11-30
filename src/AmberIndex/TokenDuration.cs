using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>duration</c> value (spec 8.5): a number and a unit, <c>ms</c> or <c>s</c>, exactly as the token
/// file holds them. The spec sets no sign or range, so negative durations are kept.
/// </summary>
/// <remarks>
/// Equality compares <see cref="Value"/> and <see cref="Unit"/> as written, so <c>1000ms</c> and <c>1s</c> are not
/// equal; compare <see cref="ToTimeSpan"/> results to compare lengths of time. <c>default(TokenDuration)</c> is
/// <c>0ms</c>.
/// </remarks>
public readonly struct TokenDuration : IEquatable<TokenDuration>
{
    // (double)long.MaxValue rounds up to 2^63, so a tick count must be strictly below it.
    private const double TickLimit = 9223372036854775808d;

    /// <summary>Creates a duration.</summary>
    /// <param name="value">The amount; any finite number.</param>
    /// <param name="unit">The unit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite, or <paramref name="unit"/> is not a defined unit.</exception>
    public TokenDuration(double value, TokenDurationUnit unit)
    {
        if (!ValueChecks.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A duration value must be a finite number.");
        }

        if (unit is not (TokenDurationUnit.Milliseconds or TokenDurationUnit.Seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(unit), unit, "A duration unit must be ms or s (spec 8.5).");
        }

        Value = value;
        Unit = unit;
    }

    /// <summary>Gets the amount, the nearest <see cref="double"/> to the number in the file.</summary>
    public double Value { get; }

    /// <summary>Gets the unit.</summary>
    public TokenDurationUnit Unit { get; }

    /// <summary>Compares two durations; see <see cref="Equals(TokenDuration)"/>.</summary>
    /// <param name="left">The first duration.</param>
    /// <param name="right">The second duration.</param>
    /// <returns><see langword="true"/> if the value and unit are equal.</returns>
    public static bool operator ==(TokenDuration left, TokenDuration right) => left.Equals(right);

    /// <summary>Compares two durations; see <see cref="Equals(TokenDuration)"/>.</summary>
    /// <param name="left">The first duration.</param>
    /// <param name="right">The second duration.</param>
    /// <returns><see langword="true"/> if the value or unit differs.</returns>
    public static bool operator !=(TokenDuration left, TokenDuration right) => !left.Equals(right);

    /// <summary>
    /// Returns the duration as a <see cref="TimeSpan"/>, rounded to the nearest tick (100 ns, ties to even), the same
    /// on every target.
    /// </summary>
    /// <returns>The duration.</returns>
    /// <exception cref="OverflowException">The duration is beyond <see cref="TimeSpan.MinValue"/> or <see cref="TimeSpan.MaxValue"/>.</exception>
    public TimeSpan ToTimeSpan()
    {
        // Ticks are computed here rather than with TimeSpan.FromMilliseconds, which rounds to whole milliseconds
        // on .NET Framework and not on net10.0.
        var ticks = Math.Round(Value * (Unit == TokenDurationUnit.Seconds ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMillisecond));
        if (ticks >= TickLimit || ticks < -TickLimit)
        {
            throw new OverflowException("The duration is too long for a TimeSpan.");
        }

        return TimeSpan.FromTicks((long)ticks);
    }

    /// <summary>Returns whether <paramref name="other"/> has the same value and unit.</summary>
    /// <param name="other">The duration to compare with.</param>
    /// <returns><see langword="true"/> if the value and unit are equal.</returns>
    public bool Equals(TokenDuration other) => Value.Equals(other.Value) && Unit == other.Unit;

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenDuration"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenDuration"/> with the same value and unit.</returns>
    public override bool Equals(object? obj) => obj is TokenDuration other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenDuration)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(ValueChecks.HashableZero(Value), Unit);

    /// <summary>Returns the shortest round-trip number followed by the unit, such as <c>200ms</c> or <c>0.5s</c>.</summary>
    /// <returns>The duration as text.</returns>
    public override string ToString() => JsonNumber.FormatDouble(Value) + (Unit == TokenDurationUnit.Milliseconds ? "ms" : "s");
}

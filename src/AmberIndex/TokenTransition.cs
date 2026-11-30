using System;

namespace AmberIndex;

/// <summary>
/// A resolved <c>transition</c> value (spec 9.5): how long an animated change between two states takes, how long it
/// waits before starting, and its timing curve.
/// </summary>
/// <remarks>
/// Equality compares every member with its own type's equality, so as written (<c>1000ms</c> is not <c>1s</c>).
/// <c>default(TokenTransition)</c> holds the default of each member.
/// </remarks>
public readonly struct TokenTransition : IEquatable<TokenTransition>
{
    /// <summary>Creates a transition.</summary>
    /// <param name="duration">How long the transition takes.</param>
    /// <param name="delay">How long to wait before the transition begins.</param>
    /// <param name="timingFunction">The transition's timing curve.</param>
    public TokenTransition(TokenDuration duration, TokenDuration delay, TokenCubicBezier timingFunction)
    {
        Duration = duration;
        Delay = delay;
        TimingFunction = timingFunction;
    }

    /// <summary>Gets how long the transition takes.</summary>
    public TokenDuration Duration { get; }

    /// <summary>Gets how long to wait before the transition begins.</summary>
    public TokenDuration Delay { get; }

    /// <summary>Gets the transition's timing curve.</summary>
    public TokenCubicBezier TimingFunction { get; }

    /// <summary>Compares two transitions; see <see cref="Equals(TokenTransition)"/>.</summary>
    /// <param name="left">The first transition.</param>
    /// <param name="right">The second transition.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public static bool operator ==(TokenTransition left, TokenTransition right) => left.Equals(right);

    /// <summary>Compares two transitions; see <see cref="Equals(TokenTransition)"/>.</summary>
    /// <param name="left">The first transition.</param>
    /// <param name="right">The second transition.</param>
    /// <returns><see langword="true"/> if any member differs.</returns>
    public static bool operator !=(TokenTransition left, TokenTransition right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same duration, delay and timing function.</summary>
    /// <param name="other">The transition to compare with.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public bool Equals(TokenTransition other) =>
        Duration.Equals(other.Duration) && Delay.Equals(other.Delay) && TimingFunction.Equals(other.TimingFunction);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenTransition"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenTransition"/> with equal members.</returns>
    public override bool Equals(object? obj) => obj is TokenTransition other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenTransition)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Duration, Delay, TimingFunction);

    /// <summary>Returns the duration, delay and curve, such as <c>200ms 0ms [0.5, 0, 1, 1]</c>, for display; not CSS.</summary>
    /// <returns>The transition as text.</returns>
    public override string ToString() => Duration + " " + Delay + " " + TimingFunction;
}

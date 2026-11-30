using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>A resolved <c>gradient</c> value (spec 9.7): one or more color stops, in file order.</summary>
/// <remarks>
/// <para>
/// Stops are kept in file order, not sorted by position. Where no stop sits at 0 or 1, the spec extends the color of
/// the nearest stop to that end of the axis; that is left to the renderer.
/// </para>
/// <para>
/// Equality compares the stops in order. <c>default(TokenGradient)</c> and <c>new TokenGradient()</c>, which for a
/// struct is the same parameterless value rather than an empty <c>params</c> call, have no stops, which no file can
/// hold.
/// </para>
/// </remarks>
public readonly struct TokenGradient : IEquatable<TokenGradient>
{
    private static readonly ReadOnlyCollection<TokenGradientStop> NoStops = new(Array.Empty<TokenGradientStop>());

    private readonly ReadOnlyCollection<TokenGradientStop>? _stops;

    /// <summary>Creates a gradient from stops in file order. The stops are copied.</summary>
    /// <param name="stops">One or more stops.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stops"/> is empty.</exception>
    public TokenGradient(params TokenGradientStop[] stops)
    {
        _stops = ValueLists.CopyNonEmpty(stops, nameof(stops));
    }

    /// <summary>Creates a gradient from stops in file order. The stops are copied.</summary>
    /// <param name="stops">One or more stops.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stops"/> is empty.</exception>
    public TokenGradient(IEnumerable<TokenGradientStop> stops)
    {
        _stops = ValueLists.CopyNonEmpty(stops, nameof(stops));
    }

    // Private, so that InternalsVisibleTo callers never bind to it instead of the validating constructor.
    private TokenGradient(ReadOnlyCollection<TokenGradientStop> stops)
    {
        _stops = stops;
    }

    // The parser's factory: stops is a fresh non-empty list nobody else holds.
    internal static TokenGradient FromParsed(ReadOnlyCollection<TokenGradientStop> stops) => new(stops);

    /// <summary>Gets the stops in file order; read-only.</summary>
    public IReadOnlyList<TokenGradientStop> Stops => _stops ?? NoStops;

    /// <summary>Compares two gradients; see <see cref="Equals(TokenGradient)"/>.</summary>
    /// <param name="left">The first gradient.</param>
    /// <param name="right">The second gradient.</param>
    /// <returns><see langword="true"/> if the stops are equal in order.</returns>
    public static bool operator ==(TokenGradient left, TokenGradient right) => left.Equals(right);

    /// <summary>Compares two gradients; see <see cref="Equals(TokenGradient)"/>.</summary>
    /// <param name="left">The first gradient.</param>
    /// <param name="right">The second gradient.</param>
    /// <returns><see langword="true"/> if the stops differ.</returns>
    public static bool operator !=(TokenGradient left, TokenGradient right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has equal stops in the same order.</summary>
    /// <param name="other">The gradient to compare with.</param>
    /// <returns><see langword="true"/> if the stops are equal in order.</returns>
    public bool Equals(TokenGradient other) => ValueLists.SequenceEqual(Stops, other.Stops);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenGradient"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenGradient"/> with equal stops.</returns>
    public override bool Equals(object? obj) => obj is TokenGradient other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenGradient)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => ValueLists.GetHashCode(Stops);

    /// <summary>Returns the stops separated by <c>", "</c>, for display; not CSS.</summary>
    /// <returns>The gradient as text.</returns>
    public override string ToString() => string.Join(", ", Stops);
}

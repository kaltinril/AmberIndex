using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>shadow</c> value (spec 9.6): one or more shadows, in file order. A file's single shadow object is a
/// one-shadow value; an array is a layered shadow.
/// </summary>
/// <remarks>
/// <para>
/// Equality compares the shadows in order, so a single shadow object and a one-element array holding the same shadow
/// are equal (the spec gives the single form no other meaning).
/// </para>
/// <para>
/// <c>default(TokenShadow)</c> and <c>new TokenShadow()</c>, which for a struct is the same parameterless value rather
/// than an empty <c>params</c> call, have no shadows, which no file can hold.
/// </para>
/// </remarks>
public readonly struct TokenShadow : IEquatable<TokenShadow>
{
    private static readonly ReadOnlyCollection<TokenShadowItem> NoShadows = new(Array.Empty<TokenShadowItem>());

    private readonly ReadOnlyCollection<TokenShadowItem>? _shadows;

    /// <summary>Creates a shadow value from shadows in file order. The shadows are copied.</summary>
    /// <param name="shadows">One or more shadows.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shadows"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="shadows"/> is empty.</exception>
    public TokenShadow(params TokenShadowItem[] shadows)
    {
        _shadows = ValueLists.CopyNonEmpty(shadows, nameof(shadows));
    }

    /// <summary>Creates a shadow value from shadows in file order. The shadows are copied.</summary>
    /// <param name="shadows">One or more shadows.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shadows"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="shadows"/> is empty.</exception>
    public TokenShadow(IEnumerable<TokenShadowItem> shadows)
    {
        _shadows = ValueLists.CopyNonEmpty(shadows, nameof(shadows));
    }

    // Private, so that InternalsVisibleTo callers never bind to it instead of the validating constructor.
    private TokenShadow(ReadOnlyCollection<TokenShadowItem> shadows)
    {
        _shadows = shadows;
    }

    // The parser's factory: shadows is a fresh non-empty list nobody else holds.
    internal static TokenShadow FromParsed(ReadOnlyCollection<TokenShadowItem> shadows) => new(shadows);

    /// <summary>Gets the shadows in file order; read-only.</summary>
    public IReadOnlyList<TokenShadowItem> Shadows => _shadows ?? NoShadows;

    /// <summary>Compares two shadow values; see <see cref="Equals(TokenShadow)"/>.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> if the shadows are equal in order.</returns>
    public static bool operator ==(TokenShadow left, TokenShadow right) => left.Equals(right);

    /// <summary>Compares two shadow values; see <see cref="Equals(TokenShadow)"/>.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> if the shadows differ.</returns>
    public static bool operator !=(TokenShadow left, TokenShadow right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has equal shadows in the same order.</summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> if the shadows are equal in order.</returns>
    public bool Equals(TokenShadow other) => ValueLists.SequenceEqual(Shadows, other.Shadows);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenShadow"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenShadow"/> with equal shadows.</returns>
    public override bool Equals(object? obj) => obj is TokenShadow other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenShadow)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => ValueLists.GetHashCode(Shadows);

    /// <summary>Returns the shadows separated by <c>", "</c>, for display; not CSS.</summary>
    /// <returns>The shadows as text.</returns>
    public override string ToString() => string.Join(", ", Shadows);
}

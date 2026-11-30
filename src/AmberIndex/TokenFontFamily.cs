using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace AmberIndex;

/// <summary>
/// A resolved <c>fontFamily</c> value (spec 8.3): one or more font names, most preferred first. A file's single
/// string is a one-name family.
/// </summary>
/// <remarks>
/// <para>
/// Equality compares the names in order, ordinally, so a single string and a one-element array with the same name
/// are equal.
/// </para>
/// <para>
/// A name may be any string, the empty string included: spec 8.3 asks only for strings, and AmberIndex does not
/// judge font names. <c>default(TokenFontFamily)</c> and <c>new TokenFontFamily()</c>, which for a struct is the
/// same parameterless value rather than an empty <c>params</c> call, have no names, which no file can hold.
/// </para>
/// </remarks>
public readonly struct TokenFontFamily : IEquatable<TokenFontFamily>
{
    private static readonly ReadOnlyCollection<string> NoNames = new(Array.Empty<string>());

    private readonly ReadOnlyCollection<string>? _names;

    /// <summary>Creates a font family from names in fallback order. The names are copied.</summary>
    /// <param name="names">One or more font names, most preferred first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="names"/> is empty or contains a null name.</exception>
    public TokenFontFamily(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length == 0)
        {
            throw new ArgumentException("A font family needs at least one name.", nameof(names));
        }

        var copy = (string[])names.Clone();
        if (Array.IndexOf(copy, null) >= 0)
        {
            throw new ArgumentException("A font name cannot be null.", nameof(names));
        }

        _names = new ReadOnlyCollection<string>(copy);
    }

    /// <summary>Gets the names, most preferred first; read-only.</summary>
    public IReadOnlyList<string> Names => _names ?? NoNames;

    /// <summary>Compares two font families; see <see cref="Equals(TokenFontFamily)"/>.</summary>
    /// <param name="left">The first family.</param>
    /// <param name="right">The second family.</param>
    /// <returns><see langword="true"/> if the names are equal in order.</returns>
    public static bool operator ==(TokenFontFamily left, TokenFontFamily right) => left.Equals(right);

    /// <summary>Compares two font families; see <see cref="Equals(TokenFontFamily)"/>.</summary>
    /// <param name="left">The first family.</param>
    /// <param name="right">The second family.</param>
    /// <returns><see langword="true"/> if the names differ.</returns>
    public static bool operator !=(TokenFontFamily left, TokenFontFamily right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same names in the same order (ordinal).</summary>
    /// <param name="other">The family to compare with.</param>
    /// <returns><see langword="true"/> if the names are equal in order.</returns>
    public bool Equals(TokenFontFamily other)
    {
        var names = Names;
        var otherNames = other.Names;
        if (names.Count != otherNames.Count)
        {
            return false;
        }

        for (var i = 0; i < names.Count; i++)
        {
            if (!string.Equals(names[i], otherNames[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenFontFamily"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenFontFamily"/> with the same names.</returns>
    public override bool Equals(object? obj) => obj is TokenFontFamily other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenFontFamily)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var name in Names)
        {
            hash.Add(name, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns the names separated by <c>", "</c>, for display; not CSS (names are not quoted).</summary>
    /// <returns>The family as text.</returns>
    public override string ToString() => string.Join(", ", Names);
}

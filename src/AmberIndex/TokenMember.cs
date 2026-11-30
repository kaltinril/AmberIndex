using System;

namespace AmberIndex;

/// <summary>
/// A member of a token or group that is not part of the DTCG structure, kept exactly as written; returned by
/// <see cref="TokenDocument.GetExtraMembers(string)"/>.
/// </summary>
public readonly struct TokenMember : IEquatable<TokenMember>
{
    private readonly string? _name;

    internal TokenMember(string name, TokenMemberKind kind, RawTokenValue value)
    {
        _name = name;
        Kind = kind;
        Value = value;
    }

    /// <summary>
    /// Gets the member's name after unescaping. A name holding an escaped unpaired surrogate (reported as
    /// <see cref="TokenErrorKind.InvalidUtf8"/>) has no text form; it is given as written, without the quotes.
    /// Empty for <c>default(TokenMember)</c>.
    /// </summary>
    public string Name => _name ?? string.Empty;

    /// <summary>Gets whether the member is an unknown <c>$</c> property or a note.</summary>
    public TokenMemberKind Kind { get; }

    /// <summary>Gets the member's value as written. Its <see cref="RawTokenValue.Type"/> is <see langword="null"/>.</summary>
    public RawTokenValue Value { get; }

    /// <summary>Compares two members; see <see cref="Equals(TokenMember)"/>.</summary>
    /// <param name="left">The first member.</param>
    /// <param name="right">The second member.</param>
    /// <returns><see langword="true"/> if the names, kinds and values are equal.</returns>
    public static bool operator ==(TokenMember left, TokenMember right) => left.Equals(right);

    /// <summary>Compares two members; see <see cref="Equals(TokenMember)"/>.</summary>
    /// <param name="left">The first member.</param>
    /// <param name="right">The second member.</param>
    /// <returns><see langword="true"/> if the names, kinds or values differ.</returns>
    public static bool operator !=(TokenMember left, TokenMember right) => !left.Equals(right);

    /// <summary>
    /// Returns whether <paramref name="other"/> has the same <see cref="Name"/> (ordinal), <see cref="Kind"/> and
    /// <see cref="Value"/> bytes, whichever documents hold them.
    /// </summary>
    /// <param name="other">The member to compare with.</param>
    /// <returns><see langword="true"/> if the names, kinds and values are equal.</returns>
    public bool Equals(TokenMember other) =>
        Kind == other.Kind && string.Equals(Name, other.Name, StringComparison.Ordinal) && Value.Equals(other.Value);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenMember"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenMember"/> with an equal name, kind and value.</returns>
    public override bool Equals(object? obj) => obj is TokenMember other && Equals(other);

    /// <summary>Returns a hash of the name, kind and value, consistent with <see cref="Equals(TokenMember)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add((int)Kind);
        hash.Add(Value);
        return hash.ToHashCode();
    }
}

namespace AmberIndex;

/// <summary>
/// A member of a token or group that is not part of the DTCG structure, kept exactly as written; returned by
/// <see cref="TokenDocument.GetExtraMembers(string)"/>.
/// </summary>
public readonly struct TokenMember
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
}

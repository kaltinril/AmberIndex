namespace AmberIndex.Reading;

/// <summary>One member of a group, token or reference object, located by spans over the document's source.</summary>
internal sealed class Member
{
    internal Member(string name, string key, bool isNameDecoded, TextSpan keySpan)
    {
        Name = name;
        Key = key;
        IsNameDecoded = isNameDecoded;
        KeySpan = keySpan;
    }

    public MemberRole Role { get; internal set; }

    /// <summary>
    /// Gets the name after unescaping; for a name holding an escaped unpaired surrogate, which has no text form, its
    /// escaped source text without the quotes.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the name that duplicates are found by (D-07): <see cref="Name"/>, except that a name with an escaped unpaired
    /// surrogate keeps that surrogate as a lone UTF-16 code unit, so it never equals a decodable name.
    /// </summary>
    public string Key { get; }

    /// <summary>Gets whether <see cref="Name"/> is the unescaped name, which is false only for an escaped unpaired surrogate.</summary>
    public bool IsNameDecoded { get; }

    /// <summary>Gets the name's span, from the opening quote to the closing quote.</summary>
    public TextSpan KeySpan { get; }

    /// <summary>Gets the value's span, from its first byte to its last.</summary>
    public TextSpan ValueSpan { get; internal set; }

    /// <summary>Gets the span from the key's opening quote to the value's last byte, without the comma after it.</summary>
    public TextSpan WholeSpan => TextSpan.FromBounds(KeySpan.Start, ValueSpan.End);

    public RawValueKind ValueKind { get; internal set; }

    /// <summary>Gets the group, token or reference object this member's value is, or null for any other value.</summary>
    public ObjectNode? Node { get; internal set; }

    /// <summary>
    /// Gets the unescaped string value of a <c>$type</c>, <c>$description</c>, <c>$deprecated</c>, <c>$ref</c> or <c>$extends</c>
    /// member, or of a <c>$value</c> string wholly in braces (a possible alias, spec 7.1.1); null for any other value, a
    /// value that is not a string, or one that holds an escaped unpaired surrogate.
    /// </summary>
    public string? Text { get; internal set; }

    /// <summary>Gets the previous member of the same object with the same name, or null when this occurrence is the first.</summary>
    public Member? Supersedes { get; internal set; }

    /// <summary>Gets the next member of the same object with the same name, or null when this occurrence is the last.</summary>
    public Member? SupersededBy { get; internal set; }

    /// <summary>Gets the occurrence of this name that reads use: the last one in the object (D-07).</summary>
    public Member Effective
    {
        get
        {
            var member = this;
            while (member.SupersededBy is { } next)
            {
                member = next;
            }

            return member;
        }
    }
}

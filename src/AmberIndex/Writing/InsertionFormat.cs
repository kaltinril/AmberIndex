namespace AmberIndex.Writing;

/// <summary>
/// How a new member of one object or array is written: taken from the container's own members where it has any (the
/// nearest sibling wins), otherwise from the document's <see cref="FormattingProfile"/>.
/// </summary>
internal sealed class InsertionFormat
{
    public InsertionFormat(
        string memberIndent,
        string closingIndent,
        string newline,
        string nameSeparator,
        string inlineGap,
        bool containerIsSingleLine,
        bool memberOnOwnLine,
        bool trailingCommas)
    {
        MemberIndent = memberIndent;
        ClosingIndent = closingIndent;
        Newline = newline;
        NameSeparator = nameSeparator;
        InlineGap = inlineGap;
        ContainerIsSingleLine = containerIsSingleLine;
        MemberOnOwnLine = memberOnOwnLine;
        TrailingCommas = trailingCommas;
    }

    /// <summary>Gets the whitespace before a new member that starts its own line.</summary>
    public string MemberIndent { get; }

    /// <summary>Gets the whitespace before the closing brace or bracket when it starts its own line.</summary>
    public string ClosingIndent { get; }

    /// <summary>Gets the line break new text uses.</summary>
    public string Newline { get; }

    /// <summary>Gets the text between a new member's name and its value; meaningless for an array.</summary>
    public string NameSeparator { get; }

    /// <summary>Gets the whitespace between a comma and a new member written on the same line.</summary>
    public string InlineGap { get; }

    /// <summary>Gets a value indicating whether the container's opening and closing brace or bracket are on one line now.</summary>
    public bool ContainerIsSingleLine { get; }

    /// <summary>
    /// Gets a value indicating whether a new member goes on its own line. A single-line <c>{}</c> in an expanded document
    /// opens up for its first member; a single-line container with members, or any container in a compact document, stays
    /// on one line.
    /// </summary>
    public bool MemberOnOwnLine { get; }

    /// <summary>Gets a value indicating whether a new last member is followed by a trailing comma.</summary>
    public bool TrailingCommas { get; }

    /// <summary>Returns this format with no trailing comma, which <c>Strict</c> reports as an error.</summary>
    public InsertionFormat WithoutTrailingCommas() => TrailingCommas
        ? new(MemberIndent, ClosingIndent, Newline, NameSeparator, InlineGap, ContainerIsSingleLine, MemberOnOwnLine, trailingCommas: false)
        : this;
}

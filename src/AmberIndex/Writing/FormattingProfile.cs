namespace AmberIndex.Writing;

/// <summary>
/// The text style of a whole document, which new text copies where no neighbour decides it (F03.4). Every string is
/// ASCII whitespace or punctuation copied from the file.
/// </summary>
internal sealed class FormattingProfile
{
    public FormattingProfile(string indentUnit, string newline, string nameSeparator, string inlineGap, bool compact, bool trailingCommas, bool finalNewline)
    {
        IndentUnit = indentUnit;
        Newline = newline;
        NameSeparator = nameSeparator;
        InlineGap = inlineGap;
        Compact = compact;
        TrailingCommas = trailingCommas;
        FinalNewline = finalNewline;
    }

    /// <summary>Gets the style of a new document (T03.9.1): 2-space indent, LF, <c>": "</c>, a trailing newline.</summary>
    public static FormattingProfile Default { get; } = new("  ", "\n", ": ", " ", compact: false, trailingCommas: false, finalNewline: true);

    /// <summary>Gets the indentation one nesting level adds, for example two spaces or a tab.</summary>
    public string IndentUnit { get; }

    /// <summary>Gets the line break: <c>"\n"</c>, <c>"\r\n"</c> or <c>"\r"</c>.</summary>
    public string Newline { get; }

    /// <summary>Gets the text between a member name's closing quote and its value, for example <c>": "</c> or <c>":"</c>.</summary>
    public string NameSeparator { get; }

    /// <summary>Gets the whitespace between a comma and the next member when both are on one line.</summary>
    public string InlineGap { get; }

    /// <summary>Gets a value indicating whether the root object holds members and is written on one line.</summary>
    public bool Compact { get; }

    /// <summary>Gets a value indicating whether most non-empty objects and arrays end with a trailing comma.</summary>
    public bool TrailingCommas { get; }

    /// <summary>Gets a value indicating whether the document ends with a line break.</summary>
    public bool FinalNewline { get; }
}

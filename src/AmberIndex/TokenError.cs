namespace AmberIndex;

/// <summary>
/// One problem found in token content. Problems in a file are reported as <see cref="TokenError"/> values,
/// never thrown as exceptions.
/// </summary>
public sealed class TokenError
{
    internal TokenError(TokenErrorKind kind, TokenErrorSeverity severity, string? path, string message, int line, int column)
    {
        Kind = kind;
        Severity = severity;
        Path = path;
        Message = message;
        Line = line;
        Column = column;
    }

    /// <summary>Gets the cause of the problem.</summary>
    public TokenErrorKind Kind { get; }

    /// <summary>Gets whether the problem is an error or a warning.</summary>
    public TokenErrorSeverity Severity { get; }

    /// <summary>
    /// Gets the dot path of the token or group the problem belongs to, the empty string for the document's root
    /// object (the top-level group), or <see langword="null"/> for a problem with the document as a whole, such as
    /// malformed JSON.
    /// </summary>
    public string? Path { get; }

    /// <summary>
    /// Gets a description of the cause. It may name the token, group or member involved, but never quotes a value
    /// from the file.
    /// </summary>
    public string Message { get; }

    /// <summary>Gets the 1-based line of the problem, or 0 when it has no position in the file.</summary>
    /// <remarks>Lines end at a line feed, a carriage return, or a carriage return followed by a line feed.</remarks>
    public int Line { get; }

    /// <summary>
    /// Gets the 1-based column of the problem, counted in UTF-16 code units from the start of the line, or 0
    /// when it has no position in the file.
    /// </summary>
    /// <remarks>A UTF-8 byte order mark at the start of the file is not counted.</remarks>
    public int Column { get; }
}

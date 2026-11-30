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

    /// <summary>
    /// Gets the document whose text the problem is in, for an entry of <see cref="TokenSet.Errors"/>; null for an entry of
    /// <see cref="TokenDocument.Errors"/>, which belongs to that document.
    /// </summary>
    /// <remarks>
    /// <see cref="Line"/> and <see cref="Column"/> count in the version of the document the set resolved, which an edit made
    /// after <see cref="TokenSet.AddLayer(TokenDocument)"/> does not change.
    /// </remarks>
    public TokenDocument? Document { get; private set; }

    /// <summary>
    /// Gets the index in <see cref="TokenSet.Layers"/> of <see cref="Document"/>, whose text <see cref="Line"/> and
    /// <see cref="Column"/> count in; null outside a token set.
    /// </summary>
    public int? LayerIndex { get; private set; }

    // The same problem as an entry of a token set: in the document at layerIndex.
    internal TokenError InLayer(TokenDocument document, int layerIndex) =>
        new(Kind, Severity, Path, Message, Line, Column) { Document = document, LayerIndex = layerIndex };

    /// <summary>Gets whether the problem is an error or a warning.</summary>
    public TokenErrorSeverity Severity { get; }

    /// <summary>
    /// Gets the dot path of the token or group the problem belongs to, the empty string for the document's root
    /// object (the top-level group), or <see langword="null"/> for a problem with the document as a whole, such as
    /// malformed JSON. Every path reaches its token or group (<see cref="TokenDocument.GetExtraMembers(string)"/>
    /// accepts it) except that of <see cref="TokenErrorKind.InvalidRootToken"/> for a <c>$root</c> object that is not a
    /// token, such as <c>accent.$root</c>. A problem inside an object no path reaches (a name no path can hold, an
    /// earlier duplicate, a child of a token) carries the path of the nearest enclosing token or group that one does.
    /// </summary>
    /// <remarks>
    /// For an entry of <see cref="TokenSet.Errors"/>, the path is one of the set's merged view, where a token may exist
    /// only through another layer or <c>$extends</c>; <see cref="TokenDocument.GetExtraMembers(string)"/> on
    /// <see cref="Document"/> accepts it only when that document writes the path itself.
    /// </remarks>
    public string? Path { get; }

    /// <summary>
    /// Gets a description of the cause. It may name the token, group or member involved, but never quotes a value
    /// from the file.
    /// </summary>
    public string Message { get; }

    /// <summary>Gets the 1-based line of the problem, or 0 when it has no position in the file.</summary>
    /// <remarks>
    /// Lines end at a line feed, a carriage return, or a carriage return followed by a line feed. For an entry of
    /// <see cref="TokenSet.Errors"/>, the line in the version of <see cref="Document"/> the set resolved.
    /// </remarks>
    public int Line { get; }

    /// <summary>
    /// Gets the 1-based column of the problem, counted in UTF-16 code units from the start of the line, or 0
    /// when it has no position in the file.
    /// </summary>
    /// <remarks>A UTF-8 byte order mark at the start of the file is not counted.</remarks>
    public int Column { get; }
}

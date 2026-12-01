using System;
using System.Globalization;
using System.Text;
using System.Threading;

namespace AmberIndex;

/// <summary>
/// One problem found in token content. Problems in a file are reported as <see cref="TokenError"/> values,
/// never thrown as exceptions.
/// </summary>
/// <remarks>
/// Two errors are equal when every member is: kind, severity, path, message, line, column, layer, and the same
/// <see cref="Document"/> instance. So two lists can be compared to tell whether anything changed.
/// </remarks>
public sealed class TokenError : IEquatable<TokenError>
{
    // The path, or what builds it on first read: the tree node or resolved token or group the problem is at (T13.2.4), so
    // many problems under a long-named group do not each copy its name unless their paths are read.
    private object? pathSource;
    private string? path;

    internal TokenError(TokenErrorKind kind, TokenErrorSeverity severity, string? path, string message, int line, int column)
        : this(kind, severity, (object?)path, message, line, column)
    {
    }

    internal TokenError(TokenErrorKind kind, TokenErrorSeverity severity, object? pathSource, string message, int line, int column)
    {
        Kind = kind;
        Severity = severity;
        if (pathSource is string text)
        {
            path = text;
        }
        else
        {
            this.pathSource = pathSource;
        }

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
    /// <see cref="Line"/> and <see cref="Column"/> count in the version of the document the set resolved; an edit or a reload
    /// resolves the set again, so they follow the document's current text.
    /// </remarks>
    public TokenDocument? Document { get; private set; }

    /// <summary>
    /// Gets the index in <see cref="TokenSet.Layers"/> of <see cref="Document"/>, whose text <see cref="Line"/> and
    /// <see cref="Column"/> count in; null outside a token set.
    /// </summary>
    public int? LayerIndex { get; private set; }

    // The same problem as an entry of a token set: in the document at layerIndex. The source is read before the path:
    // Path writes the path before it drops the source, so a dropped source means the path is there to read, while the
    // other order can miss both to a Path call on another thread between the two reads.
    internal TokenError InLayer(TokenDocument document, int layerIndex) =>
        new(Kind, Severity, Volatile.Read(ref pathSource) ?? Volatile.Read(ref path), Message, Line, Column) { Document = document, LayerIndex = layerIndex };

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
    public string? Path
    {
        get
        {
            if (Volatile.Read(ref path) is { } built)
            {
                return built;
            }

            // Another thread may have just built it and dropped the source; then its path is set.
            if (Volatile.Read(ref pathSource) is not { } source)
            {
                return Volatile.Read(ref path);
            }

            built = PathOf(source);
            Volatile.Write(ref path, built);
            Volatile.Write(ref pathSource, null);
            return built;
        }
    }

    private static string PathOf(object source) => source switch
    {
        Reading.ObjectNode node => node.Path,
        Resolving.ResolvedToken token => token.Path,
        Resolving.EffectiveGroup group => group.Path,
        _ => (string)source,
    };

    /// <summary>
    /// Gets a description of the cause. It may name the token, group, member or reference involved, quoting a name or
    /// path longer than 80 characters by its start and its length, but never quotes a value from the file.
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

    /// <summary>Returns whether <paramref name="other"/> has the same kind, severity, path, message, position, layer and document.</summary>
    /// <param name="other">The error to compare with.</param>
    public bool Equals(TokenError? other) =>
        other is not null
        && Kind == other.Kind
        && Severity == other.Severity
        && string.Equals(Path, other.Path, StringComparison.Ordinal)
        && string.Equals(Message, other.Message, StringComparison.Ordinal)
        && Line == other.Line
        && Column == other.Column
        && LayerIndex == other.LayerIndex
        && ReferenceEquals(Document, other.Document);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as TokenError);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(
        Kind, Path is null ? 0 : StringComparer.Ordinal.GetHashCode(Path), StringComparer.Ordinal.GetHashCode(Message), Line, Column, LayerIndex);

    /// <summary>
    /// Returns the kind, severity, where the problem is (its path, the root group or the document; its line and column; its
    /// layer in a token set) and the message, such as <c>MissingType (Error) at 't', line 2, column 3, layer 0: ...</c>.
    /// </summary>
    public override string ToString()
    {
        var text = new StringBuilder(TokenErrorNames.Of(Kind)).Append(" (").Append(TokenErrorNames.Of(Severity)).Append(") at ");
        text.Append(Path is null ? "the document" : Path.Length == 0 ? "the root group" : "'" + Path + "'");
        if (Line > 0)
        {
            text.Append(", line ").Append(Line.ToString(CultureInfo.InvariantCulture))
                .Append(", column ").Append(Column.ToString(CultureInfo.InvariantCulture));
        }

        if (LayerIndex is { } layer)
        {
            text.Append(", layer ").Append(layer.ToString(CultureInfo.InvariantCulture));
        }

        return text.Append(": ").Append(Message).ToString();
    }
}

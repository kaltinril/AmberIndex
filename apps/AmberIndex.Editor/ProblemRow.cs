namespace AmberIndex.Editor;

using System.Globalization;

/// <summary>One problem of the open file as the problems list and the details pane show it.</summary>
public sealed class ProblemRow
{
    internal ProblemRow(TokenError error)
    {
        Error = error;
        IsError = error.Severity == TokenErrorSeverity.Error;
        Location = error.Line.ToString(CultureInfo.InvariantCulture) + ":" + error.Column.ToString(CultureInfo.InvariantCulture);
        Path = string.IsNullOrEmpty(error.Path) ? null : error.Path;
        Kind = error.Kind.ToString();
        Message = error.Message;
    }

    /// <summary>Gets the problem.</summary>
    public TokenError Error { get; }

    /// <summary>Gets whether it is an error rather than a warning.</summary>
    public bool IsError { get; }

    /// <summary>Gets whether it is a warning.</summary>
    public bool IsWarning => !IsError;

    /// <summary>Gets where it is in the file: <c>line:column</c>.</summary>
    public string Location { get; }

    /// <summary>Gets the token or group path it names, or <see langword="null"/> for the file as a whole.</summary>
    public string? Path { get; }

    /// <summary>Gets its kind, such as <c>MissingAliasTarget</c>.</summary>
    public string Kind { get; }

    /// <summary>Gets the library's message.</summary>
    public string Message { get; }

    /// <summary>Gets what a screen reader says for the row: its severity, kind, path and message.</summary>
    public string AccessibleName => (IsError ? "Error " : "Warning ") + Kind + (Path is null ? string.Empty : " at " + Path) + ": " + Message;
}

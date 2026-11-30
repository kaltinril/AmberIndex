using System;

namespace AmberIndex;

/// <summary>
/// How a new document created by <see cref="TokenDocument.Create(TokenFormatting)"/> writes its text until it has members
/// to copy: the indent of one nesting level and the line break.
/// </summary>
/// <remarks>
/// The values are copied when the document is created, so changing them later has no effect on it. Once a document has
/// members, new text copies its neighbours instead (the indent and line break of the text around it).
/// </remarks>
public sealed class TokenFormatting
{
    private string indent = "  ";
    private string newLine = "\n";

    /// <summary>
    /// Gets or sets the indent of one nesting level: one or more spaces or tabs, such as two spaces (the default) or a tab.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Indent
    {
        get => indent;
        set => indent = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Gets or sets the line break: <c>"\n"</c> (the default), <c>"\r\n"</c> or <c>"\r"</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string NewLine
    {
        get => newLine;
        set => newLine = value ?? throw new ArgumentNullException(nameof(value));
    }
}

namespace AmberIndex;

/// <summary>Options for <see cref="TokenDocument.Load(System.IO.Stream, TokenLoadOptions)"/> and its overloads.</summary>
/// <remarks>The options are read once during the load; changing them afterwards has no effect on the document.</remarks>
public sealed class TokenLoadOptions
{
    /// <summary>
    /// Gets or sets whether content outside the DTCG and JSON specifications is reported as an error.
    /// </summary>
    /// <remarks>
    /// <see cref="Strict"/> changes only which <see cref="TokenError"/> entries are reported and at what
    /// severity; it never changes what is parsed or kept. JSON comments and trailing commas load in both modes
    /// and are kept byte for byte; under <see cref="Strict"/> each one is reported as
    /// <see cref="TokenErrorKind.StrictJsonViolation"/> with <see cref="TokenErrorSeverity.Error"/>.
    /// The default is <see langword="false"/>.
    /// </remarks>
    public bool Strict { get; set; }

    /// <summary>
    /// Gets or sets the path of the file the content comes from, recorded as <see cref="TokenDocument.SourcePath"/> so a
    /// <see cref="TokenFileWatcher"/> can map the document to its file. Never opened by a load; the default is
    /// <see langword="null"/>.
    /// </summary>
    public string? SourcePath { get; set; }
}

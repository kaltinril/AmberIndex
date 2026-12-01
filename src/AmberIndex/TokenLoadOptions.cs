using System;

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

    /// <summary>
    /// Gets or sets the largest document that is read, in UTF-8 bytes (a byte order mark included). A larger one is
    /// reported as <see cref="TokenErrorKind.FileTooLarge"/> and nothing in it is read; its bytes are still kept, so saving it
    /// writes them back unchanged. The default is 16 MB (16,777,216 bytes); raise it for a larger file.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public long MaxFileSize
    {
        get => maxFileSize;
        set => maxFileSize = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The limit must be at least 1 byte.");
    }

    /// <summary>
    /// Gets or sets the longest chain of whole-value references (aliases, and pointers to a whole token) a token of this
    /// document resolves through, counted in links: <c>{a}</c> naming a token with a literal value is one link. A token
    /// past the limit is reported as <see cref="TokenErrorKind.AliasChainTooLong"/> and has no value. The default is 1,024;
    /// raise it for longer chains.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxAliasChainLength
    {
        get => maxAliasChainLength;
        set => maxAliasChainLength = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The limit must be at least 1 link.");
    }

    internal const long DefaultMaxFileSize = 16L * 1024 * 1024;

    internal const int DefaultMaxAliasChainLength = 1024;

    private long maxFileSize = DefaultMaxFileSize;

    private int maxAliasChainLength = DefaultMaxAliasChainLength;
}

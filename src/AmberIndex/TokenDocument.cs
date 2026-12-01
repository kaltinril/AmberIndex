using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AmberIndex.Internal;
using AmberIndex.Reading;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <summary>One parsed DTCG token file, keeping its exact original bytes.</summary>
/// <remarks>
/// Reading members (<see cref="Errors"/>, <see cref="Version"/>, <see cref="Save(Stream)"/>, <see cref="ToUtf8Bytes"/>,
/// <see cref="ToString"/>, <see cref="GetExtraMembers(string)"/>) each see one whole version of the document and are
/// safe from any thread, also while another thread edits it. Edits are applied one at a time.
/// </remarks>
public sealed partial class TokenDocument
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UTF8Encoding ReplacingUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private readonly object editLock = new();
    private readonly bool strict;
    private readonly long maxFileSize;
    private readonly int maxAliasChainLength;

    // The style new text falls back on where the file has no sample of it: the formatting a created document was given.
    private readonly Writing.FormattingProfile defaults;

    // Every read takes this reference once; an applied edit publishes a whole new version with one write (object model
    // section 6), so a reader never sees new bytes with an old tree.
    private volatile DocumentState state;

    // Recorded at load from the options, never opened by a load (public API draft 1.1).
    private string? sourcePath;

    private TokenDocument(byte[] source, TokenError[] errors, ObjectNode? root, TokenLoadOptions options, Writing.FormattingProfile? defaults = null)
    {
        state = new DocumentState(source, errors, root, version: 0);
        strict = options.Strict;
        maxFileSize = options.MaxFileSize;
        maxAliasChainLength = options.MaxAliasChainLength;
        this.defaults = defaults ?? Writing.FormattingProfile.Default;
    }

    /// <summary>Gets the problems found in the document's current text, in source order. Empty when there are none.</summary>
    /// <remarks>
    /// A document that is not well-formed UTF-8 JSON with an object at its root holds exactly one entry with
    /// <see cref="TokenErrorSeverity.Error"/>; its bytes are still kept unchanged. After an applied edit the list
    /// describes the edited text; a refused edit leaves it as it was.
    /// <para>
    /// The list holds what reading this one file finds. Type and alias problems (such as a token with no type, or an alias
    /// whose target is missing) depend on the other layers a token set merges with the file, so they are reported by the
    /// token set, never here; a tool that works on one file reads them from a token set holding that one file.
    /// </para>
    /// </remarks>
    public IReadOnlyList<TokenError> Errors => state.Errors;

    /// <summary>
    /// Gets the number of applied edits that changed the document's text since it was loaded: 0 after loading, and one
    /// more after each such edit. A refused edit, or one that sets a value the token already has, leaves it unchanged.
    /// </summary>
    public int Version => state.Version;

    /// <summary>
    /// Gets a copy of the options the document was loaded with; a new copy on every read, so changing it does not change
    /// the document.
    /// </summary>
    public TokenLoadOptions Options => new() { Strict = strict, SourcePath = sourcePath, MaxFileSize = maxFileSize, MaxAliasChainLength = maxAliasChainLength };

    /// <summary>
    /// Gets the path of the file the document was loaded from: the full path <see cref="LoadFile(string)"/> read, or the
    /// load options' <see cref="TokenLoadOptions.SourcePath"/>; null otherwise. A <see cref="TokenFileWatcher"/> maps the
    /// document to its file by it.
    /// </summary>
    public string? SourcePath => sourcePath;

    // The exact current bytes, BOM included, in an exact-size array that is never mutated after construction.
    internal ReadOnlyMemory<byte> Source => state.Source;

    // Resolves the current version: its bytes and tree are read from one state, so an edit on another thread cannot pair
    // new bytes with an old tree.
    internal Resolving.ResolvedTokens Resolve()
    {
        var current = state;
        return Resolving.TokenResolver.Resolve(current.Source, current.Root, strict, maxAliasChainLength);
    }

    // The token set this document is a layer of, if any: at most one at a time (public API draft 1.3, "Layer membership").
    private TokenSet? owner;

    // Whether an edit inside the current EnterEdit scope applied a new version, so the owner set is told once the scope's
    // locks are released.
    private bool editApplied;

    // The path of a number set over a number by the edit in the current scope, so the owner set may patch its state for it
    // instead of resolving every layer (T14.3.2); null for every other edit.
    private string? editNumberPath;

    // Makes the set this document's owner when it has none; returns the owner it had, null when the claim succeeded.
    internal TokenSet? Join(TokenSet set) => System.Threading.Interlocked.CompareExchange(ref owner, set, null);

    // The set this document is a layer of, if any.
    internal TokenSet? Owner => System.Threading.Volatile.Read(ref owner);

    // Frees the document from the set it left (RemoveLayer, SetLayers), so another set may take it.
    internal void Leave(TokenSet set) => System.Threading.Interlocked.CompareExchange(ref owner, null, set);

    // A reload: the content of a document loaded with this one's options becomes this document's next version, so Version
    // grows with every state (TokenDocument.ReplaceText's stale-span guard relies on it).
    internal void ReplaceWith(TokenDocument loaded)
    {
        lock (editLock)
        {
            var next = loaded.state;
            state = new DocumentState(next.Source, next.Errors, next.Root, state.Version + 1);
        }
    }

    // The current version as a token set merges it, with that same version's load errors.
    internal Resolving.ResolveLayer ToLayer(out IReadOnlyList<TokenError> errors)
    {
        var current = state;
        errors = current.Errors;
        return new Resolving.ResolveLayer(current.Source, current.Root, strict, maxAliasChainLength);
    }

    // The root group, or null when the document could not be read (no partial tree, object model section 2).
    internal ObjectNode? Root => state.Root;

    /// <summary>
    /// Returns the members of a token or group that are not part of the DTCG structure: unknown <c>$</c>
    /// properties and notes (plain members whose value is not an object), each exactly as written.
    /// </summary>
    /// <param name="path">
    /// The dot path of the token or group, such as <c>Enemy.Speed</c>; the empty string for the document's root
    /// object.
    /// </param>
    /// <returns>
    /// The members in source order; for a name used more than once, only its last occurrence, which is the one
    /// read. Empty when there are none. The root object's <c>$schema</c> is included as an unknown property.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">
    /// No token or group has that path, including when the document could not be read.
    /// </exception>
    /// <remarks>
    /// Each such member is also reported in <see cref="Errors"/>, as <see cref="TokenErrorKind.UnknownProperty"/>
    /// or <see cref="TokenErrorKind.InvalidMember"/>, except the root object's <c>$schema</c>.
    /// </remarks>
    public IReadOnlyList<TokenMember> GetExtraMembers(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var node = FindNode(path) ?? throw new KeyNotFoundException($"No token or group has the path '{Excerpt.Of(path)}'.");
        var extra = new List<TokenMember>();
        foreach (var member in node.Members)
        {
            if (member.SupersededBy is not null)
            {
                continue;
            }

            if (member.Role is MemberRole.UnknownProperty or MemberRole.NoteMember)
            {
                var kind = member.Role == MemberRole.NoteMember ? TokenMemberKind.Note : TokenMemberKind.UnknownProperty;
                extra.Add(new TokenMember(member.Name, kind, node.Raw(member)));
            }
        }

        return extra.ToArray();
    }

    /// <summary>Writes the document's current bytes to a stream: exactly the loaded bytes when nothing was edited.</summary>
    /// <param name="destination">The stream, written at its current position. It is not flushed or disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> does not support writing.</exception>
    /// <remarks>
    /// Nothing is re-serialized: indentation, key order, number text, line endings, a byte order mark, comments and
    /// everything else stay as they were, except the text an applied edit replaced. A document that could not be read
    /// writes its original bytes. An exception the stream throws while being written propagates unchanged.
    /// </remarks>
    public void Save(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The stream does not support writing.", nameof(destination));
        }

        var source = state.Source;
        destination.Write(source, 0, source.Length);
    }

    /// <summary>Returns a copy of the document's current bytes, the same bytes <see cref="Save(Stream)"/> writes.</summary>
    /// <returns>A new array the caller owns.</returns>
    public byte[] ToUtf8Bytes() => (byte[])state.Source.Clone();

    /// <summary>Returns the document's current text: its bytes decoded as UTF-8.</summary>
    /// <returns>
    /// The text, starting with U+FEFF when the file has a UTF-8 byte order mark, so loading the string again gives the
    /// same bytes. For a document whose bytes are not valid UTF-8, each invalid sequence becomes U+FFFD.
    /// </returns>
    public override string ToString() => ReplacingUtf8.GetString(state.Source);

    // Walks the tree one name at a time; names never contain a period (spec 5.1.1), so splitting is exact.
    internal ObjectNode? FindNode(string path) => FindNode(Root, path);

    internal static ObjectNode? FindNode(ObjectNode? root, string path)
    {
        if (root is null || path.Length == 0)
        {
            return root;
        }

        var node = root;
        foreach (var name in path.Split('.'))
        {
            node = node.FindChild(name);
            if (node is null)
            {
                return null;
            }
        }

        return node.IsAddressable ? node : null;
    }

    /// <summary>
    /// Creates an empty document: <c>{}</c> and a line feed, whose new text uses a two-space indent and LF line breaks.
    /// </summary>
    /// <returns>A new document with no errors at <see cref="Version"/> 0, read in the lenient mode.</returns>
    /// <remarks>New text copies the document's own members once it has some, as in a loaded document.</remarks>
    public static TokenDocument Create() => Create(new TokenFormatting());

    /// <summary>
    /// Creates an empty document: <c>{}</c> and <paramref name="formatting"/>'s line break, whose new text uses
    /// <paramref name="formatting"/>'s indent and line break wherever the document gives no sample of its own.
    /// </summary>
    /// <param name="formatting">The indent and line break, copied now.</param>
    /// <returns>A new document with no errors at <see cref="Version"/> 0, read in the lenient mode.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formatting"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The indent is empty or holds anything but spaces and tabs, or the line break is not <c>"\n"</c>, <c>"\r\n"</c> or <c>"\r"</c>.
    /// </exception>
    /// <remarks>
    /// Other style follows the defaults of a new file: <c>": "</c> between a name and its value, no trailing commas, and
    /// one member per line. New text copies the document's own members once it has some, as in a loaded document.
    /// </remarks>
    public static TokenDocument Create(TokenFormatting formatting)
    {
        ArgumentNullException.ThrowIfNull(formatting);
        var indent = formatting.Indent;
        var newline = formatting.NewLine;
        if (indent.Length == 0)
        {
            throw new ArgumentException("The indent must hold at least one space or tab.", nameof(formatting));
        }

        foreach (var c in indent)
        {
            if (c is not (' ' or '\t'))
            {
                throw new ArgumentException("The indent must hold only spaces and tabs.", nameof(formatting));
            }
        }

        if (newline is not ("\n" or "\r\n" or "\r"))
        {
            throw new ArgumentException("The line break must be \"\\n\", \"\\r\\n\" or \"\\r\".", nameof(formatting));
        }

        var profile = new Writing.FormattingProfile(indent, newline, ": ", " ", compact: false, trailingCommas: false, finalNewline: true);
        var source = Writing.JsonText.Utf8("{}" + newline);
        var options = new TokenLoadOptions();
        var (errors, root) = DocumentReader.Read(source, strict: false, options.MaxFileSize);
        return new TokenDocument(source, errors, root, options, profile);
    }

    /// <summary>Loads a token file from a stream of UTF-8 JSON, with the default options.</summary>
    /// <param name="utf8Json">The stream, read from its current position to its end without seeking, so non-seekable streams work. It is not disposed.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="utf8Json"/> does not support reading.</exception>
    /// <exception cref="IOException">
    /// The stream is longer than the in-memory buffer can hold (about 2 GB). This is an environment or
    /// programmer error, not a <see cref="TokenError"/>.
    /// </exception>
    /// <remarks>An exception the stream throws while being read propagates unchanged.</remarks>
    public static TokenDocument Load(Stream utf8Json) => Load(utf8Json, new TokenLoadOptions());

    /// <summary>Loads a token file from a stream of UTF-8 JSON.</summary>
    /// <param name="utf8Json">The stream, read from its current position to its end without seeking, so non-seekable streams work. It is not disposed.</param>
    /// <param name="options">The load options.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="utf8Json"/> does not support reading.</exception>
    /// <exception cref="IOException">
    /// The stream is longer than the in-memory buffer can hold (about 2 GB). This is an environment or
    /// programmer error, not a <see cref="TokenError"/>.
    /// </exception>
    /// <remarks>An exception the stream throws while being read propagates unchanged.</remarks>
    public static TokenDocument Load(Stream utf8Json, TokenLoadOptions options)
    {
        if (utf8Json is null)
        {
            throw new ArgumentNullException(nameof(utf8Json));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (!utf8Json.CanRead)
        {
            throw new ArgumentException("The stream does not support reading.", nameof(utf8Json));
        }

        return FromSource(Internal.Utf8Source.ReadAll(utf8Json), options);
    }

    /// <summary>
    /// Reads a token file, as <see cref="Load(Stream)"/> would read <c>File.OpenRead(path)</c>, and records its full path
    /// as <see cref="SourcePath"/>, so a <see cref="TokenFileWatcher"/> can map it. A convenience, never the only way in:
    /// a stream or a string loads on every runtime.
    /// </summary>
    /// <param name="path">The file's path; a relative path resolves against the current directory.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>An exception opening or reading the file (it does not exist, it is locked) is thrown unchanged.</remarks>
    public static TokenDocument LoadFile(string path) => LoadFile(path, new TokenLoadOptions());

    /// <summary>Reads a token file with the given options and records its full path as <see cref="SourcePath"/>.</summary>
    /// <param name="path">The file's path; a relative path resolves against the current directory.</param>
    /// <param name="options">The load options; their <see cref="TokenLoadOptions.SourcePath"/> is replaced by the file's full path.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <remarks>An exception opening or reading the file (it does not exist, it is locked) is thrown unchanged.</remarks>
    public static TokenDocument LoadFile(string path, TokenLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        var fullPath = Path.GetFullPath(path);
        // Shared as the watcher's opener shares it, so an editor holding the file open for writing does not stop the load.
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return FromSource(Internal.Utf8Source.ReadAll(stream), new TokenLoadOptions { Strict = options.Strict, SourcePath = fullPath, MaxFileSize = options.MaxFileSize, MaxAliasChainLength = options.MaxAliasChainLength });
    }

    /// <summary>Loads a token file from a JSON string, with the default options.</summary>
    /// <param name="json">The JSON text. A leading U+FEFF is kept as a UTF-8 byte order mark.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    public static TokenDocument Load(string json) => Load(json, new TokenLoadOptions());

    /// <summary>Loads a token file from a JSON string.</summary>
    /// <param name="json">The JSON text. A leading U+FEFF is kept as a UTF-8 byte order mark.</param>
    /// <param name="options">The load options.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The string is encoded once as UTF-8. A string holding an unpaired surrogate has no UTF-8 form: it is
    /// reported as <see cref="TokenErrorKind.InvalidUtf8"/>, and the document keeps its UTF-8 encoding with
    /// each unpaired surrogate replaced by U+FFFD.
    /// </remarks>
    public static TokenDocument Load(string json, TokenLoadOptions options)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        try
        {
            return FromSource(StrictUtf8.GetBytes(json), options);
        }
        catch (EncoderFallbackException)
        {
            var source = ReplacingUtf8.GetBytes(json);
            if (source.Length > options.MaxFileSize)
            {
                return FromSource(source, options);
            }

            var byteOffset = ReplacingUtf8.GetByteCount(json.Substring(0, IndexOfUnpairedSurrogate(json)));
            return new TokenDocument(source, [DocumentReader.UnpairedSurrogate(source, byteOffset)], root: null, options) { sourcePath = options.SourcePath };
        }
    }

    /// <summary>Loads a token file from UTF-8 JSON bytes, with the default options.</summary>
    /// <param name="utf8Json">The UTF-8 bytes, copied into the document. A leading UTF-8 byte order mark is kept.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    public static TokenDocument Load(ReadOnlySpan<byte> utf8Json) => Load(utf8Json, new TokenLoadOptions());

    /// <summary>Loads a token file from UTF-8 JSON bytes.</summary>
    /// <param name="utf8Json">The UTF-8 bytes, copied into the document. A leading UTF-8 byte order mark is kept.</param>
    /// <param name="options">The load options.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static TokenDocument Load(ReadOnlySpan<byte> utf8Json, TokenLoadOptions options)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        return FromSource(utf8Json.ToArray(), options);
    }

    private static TokenDocument FromSource(byte[] source, TokenLoadOptions options)
    {
        var (errors, root) = DocumentReader.Read(source, options.Strict, options.MaxFileSize);
        return new TokenDocument(source, errors, root, options) { sourcePath = options.SourcePath };
    }

    private static int IndexOfUnpairedSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    // One version of the document. Immutable, so the bytes, tree and errors a reader gets always belong together.
    internal sealed class DocumentState
    {
        public DocumentState(byte[] source, TokenError[] errors, ObjectNode? root, int version)
            : this(source, Array.AsReadOnly(errors), root, version)
        {
        }

        public DocumentState(byte[] source, IReadOnlyList<TokenError> errors, ObjectNode? root, int version)
        {
            Source = source;
            Errors = errors;
            Root = root;
            Version = version;
        }

        public byte[] Source { get; }

        public IReadOnlyList<TokenError> Errors { get; }

        public ObjectNode? Root { get; }

        public int Version { get; }

        // This version's resolution, filled in on first use (TokenDocument.ResolvedOf).
        public ResolvedTokens? Resolved;
    }
}

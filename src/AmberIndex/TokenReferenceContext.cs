using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;

namespace AmberIndex;

/// <summary>
/// The token files a content file names by alias, and the resolution of its <see cref="TokenReference"/>s against them:
/// alias, then file, then dot path, then a typed value or a <see cref="TokenReferenceError"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each file is a path relative to <see cref="BaseDirectory"/> (usually the content file's folder), is read on first
/// use, once however many aliases name it, and becomes its own one-layer <see cref="TokenSet"/>. The files are
/// unrelated to each other; to stack overrides of one token set, use <see cref="TokenSet"/> layers instead.
/// </para>
/// <para>Not thread-safe: use a context from one thread, such as an editor's UI thread.</para>
/// </remarks>
public sealed class TokenReferenceContext
{
    private const string TokenFileExtension = ".tokens.json";
    private const string FallbackAlias = "Tokens";

    // One file named with other casing loads once where the file system ignores case, as TokenFileWatcher matches paths.
    private static readonly StringComparer PathComparer =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    private readonly Func<string, Stream> open;
    private readonly Dictionary<string, string> files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LoadedFile> loaded = new(PathComparer);

    /// <summary>Creates a context that reads its token files from disk.</summary>
    /// <param name="baseDirectory">The folder relative file paths resolve against; a relative folder resolves against the current directory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="baseDirectory"/> is <see langword="null"/>.</exception>
    public TokenReferenceContext(string baseDirectory)
        : this(baseDirectory, OpenFile)
    {
    }

    /// <summary>Creates a context that reads its token files through <paramref name="open"/>, for a content stream, a web fetch or a test.</summary>
    /// <param name="baseDirectory">The folder relative file paths resolve against; a relative folder resolves against the current directory.</param>
    /// <param name="open">
    /// Opens the file at a full path for reading. It throws <see cref="FileNotFoundException"/> or
    /// <see cref="DirectoryNotFoundException"/> for a file that does not exist, and <see cref="IOException"/>,
    /// <see cref="UnauthorizedAccessException"/>, <see cref="ArgumentException"/> or <see cref="NotSupportedException"/>
    /// for one it cannot read or a path it cannot handle; the context reports each as a
    /// <see cref="TokenReferenceError"/>. The context disposes the stream.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="baseDirectory"/> or <paramref name="open"/> is <see langword="null"/>.</exception>
    public TokenReferenceContext(string baseDirectory, Func<string, Stream> open)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);
        ArgumentNullException.ThrowIfNull(open);
        BaseDirectory = Path.GetFullPath(baseDirectory);
        this.open = open;
    }

    private delegate bool TryRead<T>(TokenSet tokens, string path, out T value);

    /// <summary>Gets the full path of the folder relative file paths resolve against.</summary>
    public string BaseDirectory { get; }

    /// <summary>Gets each alias with its file path as it was added (relative or full).</summary>
    public IReadOnlyDictionary<string, string> Files => files;

    /// <summary>Names the token file at <paramref name="path"/> with <paramref name="alias"/>. The file is read when a reference first needs it.</summary>
    /// <param name="alias">The alias references use, such as <c>Boss</c>.</param>
    /// <param name="path">
    /// The file's path, relative to <see cref="BaseDirectory"/> (<c>..</c> included) or a full local path on any drive, such
    /// as <c>../Boss.tokens.json</c>. A network path (<c>\\server\share</c>, <c>//server/share</c>), a device path
    /// (<c>\\.\</c>, <c>\\?\</c>, <c>//./</c>, <c>//?/</c>) and a character no Windows file name holds (a control
    /// character, <c>"</c>, <c>*</c>, <c>&lt;</c>, <c>&gt;</c>, <c>?</c>, <c>|</c>, or <c>:</c> other than a drive's) are
    /// refused on every system.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> or <paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The alias is not one a <see cref="TokenReference"/> can hold or another file already has it, or <paramref name="path"/>
    /// is empty, a network or device path, or holds a refused character.
    /// </exception>
    public void AddFile(string alias, string path)
    {
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentNullException.ThrowIfNullOrEmpty(path);
        if (!TokenReference.IsValidAlias(alias))
        {
            throw new ArgumentException("An alias is not empty, has no whitespace at either end and holds no ':', '{' or '}'.", nameof(alias));
        }

        if (PathProblem(path) is { } problem)
        {
            throw new ArgumentException("The path '" + path + "' " + problem, nameof(path));
        }

        if (files.ContainsKey(alias))
        {
            throw new ArgumentException("A file already has the alias '" + alias + "'.", nameof(alias));
        }

        files.Add(alias, path);
    }

    /// <summary>Removes an alias. Its file is forgotten once no alias names it, and is read again if added back.</summary>
    /// <param name="alias">The alias.</param>
    /// <returns>False when no file has the alias.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> is <see langword="null"/>.</exception>
    public bool RemoveFile(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        if (!files.TryGetValue(alias, out var path))
        {
            return false;
        }

        files.Remove(alias);
        var key = KeyOf(path);
        foreach (var other in files.Values)
        {
            if (PathComparer.Equals(KeyOf(other), key))
            {
                return true;
            }
        }

        loaded.Remove(key);
        return true;
    }

    /// <summary>
    /// Gets the alias for the token file at <paramref name="path"/>: the one it already has, or a new one made from its file
    /// name (<c>Boss.tokens.json</c> is <c>Boss</c>), numbered when another file has that alias (<c>Boss2</c>). A new alias
    /// is not added; pass it to <see cref="AddFile(string, string)"/>.
    /// </summary>
    /// <param name="path">The file's path, relative to <see cref="BaseDirectory"/> or full.</param>
    /// <returns>An alias a <see cref="TokenReference"/> can hold: the characters <c>:</c>, <c>{</c> and <c>}</c> are dropped, and a name left empty becomes <c>Tokens</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public string SuggestAlias(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var key = KeyOf(path);
        foreach (var file in files)
        {
            if (PathComparer.Equals(KeyOf(file.Value), key))
            {
                return file.Key;
            }
        }

        var name = FileName(path);
        name = name.EndsWith(TokenFileExtension, StringComparison.OrdinalIgnoreCase)
            ? name.Substring(0, name.Length - TokenFileExtension.Length)
            : Path.GetFileNameWithoutExtension(name);
        var kept = new char[name.Length];
        var count = 0;
        foreach (var c in name)
        {
            if (c is not (':' or '{' or '}'))
            {
                kept[count++] = c;
            }
        }

        name = new string(kept, 0, count).Trim();
        if (name.Length == 0)
        {
            name = FallbackAlias;
        }

        while (files.ContainsKey(name))
        {
            name = NextNumbered(name);
        }

        return name;
    }

    /// <summary>Gets the token set of an aliased file, reading the file if no reference has yet, for a picker or for handles.</summary>
    /// <param name="alias">The alias.</param>
    /// <param name="tokens">The file's tokens, or <see langword="null"/> when the method returns false.</param>
    /// <returns>False when no file has the alias, or its file could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> is <see langword="null"/>.</exception>
    public bool TryGetTokenSet(string alias, [NotNullWhen(true)] out TokenSet? tokens)
    {
        ArgumentNullException.ThrowIfNull(alias);
        tokens = files.TryGetValue(alias, out var path) ? Load(path, FullPathOf(path)).Tokens : null;
        return tokens is not null;
    }

    /// <summary>
    /// Reads an aliased file again, after it changed on disk. A file read before keeps its <see cref="TokenSet"/>, which
    /// raises <see cref="TokenSet.Changed"/> for exactly what changed, and a token the new content breaks keeps its last
    /// good value, as <see cref="TokenSet.Reload(int, Stream)"/> does.
    /// </summary>
    /// <param name="alias">The alias.</param>
    /// <returns>False when no file has the alias or the file could not be read; a file read before then keeps its tokens.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> is <see langword="null"/>.</exception>
    public bool Reload(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        if (!files.TryGetValue(alias, out var path))
        {
            return false;
        }

        var fullPath = FullPathOf(path);
        if (fullPath is null || !loaded.TryGetValue(fullPath, out var file) || file.Tokens is null)
        {
            loaded.Remove(fullPath ?? path);
            return Load(path, fullPath).Tokens is not null;
        }

        Stream stream;
        try
        {
            stream = open(fullPath);
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return false;
        }

        try
        {
            file.Tokens.Reload(0, stream);
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return false;
        }
        finally
        {
            stream.Dispose();
        }

        // TokenSet.Reload reports a stream that fails while read as ReadFailed rather than throwing.
        foreach (var error in file.Tokens.Errors)
        {
            if (error.Kind == TokenErrorKind.ReadFailed)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tries to resolve a reference to a <c>number</c> token's value as a <see cref="double"/>.</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="value">The value (for a token in error, its last good value), or 0 when the method returns false.</param>
    /// <param name="error">Why the reference did not resolve, or <see langword="null"/> when the method returns true.</param>
    /// <returns>False when the reference does not resolve to a value of this type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public bool TryResolveDouble(TokenReference reference, out double value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "number", static (TokenSet t, string p, out double v) => t.TryGetDouble(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>number</c> token's value as a <see cref="float"/>.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveSingle(TokenReference reference, out float value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "number", static (TokenSet t, string p, out float v) => t.TryGetSingle(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>number</c> token's value as an <see cref="int"/>; a number with a fraction does not resolve.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveInt32(TokenReference reference, out int value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "number", static (TokenSet t, string p, out int v) => t.TryGetInt32(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>dimension</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveDimension(TokenReference reference, out TokenDimension value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "dimension", static (TokenSet t, string p, out TokenDimension v) => t.TryGetDimension(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>duration</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveDuration(TokenReference reference, out TokenDuration value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "duration", static (TokenSet t, string p, out TokenDuration v) => t.TryGetDuration(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>fontWeight</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveFontWeight(TokenReference reference, out TokenFontWeight value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "fontWeight", static (TokenSet t, string p, out TokenFontWeight v) => t.TryGetFontWeight(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>fontFamily</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveFontFamily(TokenReference reference, out TokenFontFamily value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "fontFamily", static (TokenSet t, string p, out TokenFontFamily v) => t.TryGetFontFamily(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>color</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveColor(TokenReference reference, out TokenColor value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "color", static (TokenSet t, string p, out TokenColor v) => t.TryGetColor(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>cubicBezier</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveCubicBezier(TokenReference reference, out TokenCubicBezier value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "cubicBezier", static (TokenSet t, string p, out TokenCubicBezier v) => t.TryGetCubicBezier(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>strokeStyle</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveStrokeStyle(TokenReference reference, out TokenStrokeStyle value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "strokeStyle", static (TokenSet t, string p, out TokenStrokeStyle v) => t.TryGetStrokeStyle(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>border</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveBorder(TokenReference reference, out TokenBorder value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "border", static (TokenSet t, string p, out TokenBorder v) => t.TryGetBorder(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>transition</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveTransition(TokenReference reference, out TokenTransition value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "transition", static (TokenSet t, string p, out TokenTransition v) => t.TryGetTransition(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>shadow</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveShadow(TokenReference reference, out TokenShadow value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "shadow", static (TokenSet t, string p, out TokenShadow v) => t.TryGetShadow(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>gradient</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveGradient(TokenReference reference, out TokenGradient value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "gradient", static (TokenSet t, string p, out TokenGradient v) => t.TryGetGradient(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a <c>typography</c> token's value.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveTypography(TokenReference reference, out TokenTypography value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, "typography", static (TokenSet t, string p, out TokenTypography v) => t.TryGetTypography(p, out v), out value, out error);

    /// <summary>Tries to resolve a reference to a token's value as written where it resolves, for any type, as <see cref="TokenSet.TryGetRaw(string, out RawTokenValue)"/> reads it.</summary>
    /// <inheritdoc cref="TryResolveDouble(TokenReference, out double, out TokenReferenceError?)"/>
    public bool TryResolveRaw(TokenReference reference, out RawTokenValue value, [NotNullWhen(false)] out TokenReferenceError? error) =>
        TryResolve(reference, null, static (TokenSet t, string p, out RawTokenValue v) => t.TryGetRaw(p, out v), out value, out error);

    private static Stream OpenFile(string fullPath) =>
        new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    // ArgumentException and NotSupportedException are what a path the runtime cannot handle throws (a ':' past the drive on
    // .NET Framework) from Path or an opener; the context reports them like any unreadable file.
    private static bool IsReadFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    // Why AddFile refuses the path, or null. The same rule on every system, so a content file that loads on one loads on all.
    private static string? PathProblem(string path)
    {
        if (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
        {
            return "is a network or device path; only local files can be token files.";
        }

        for (var i = 0; i < path.Length; i++)
        {
            var c = path[i];
            if (c < ' ' || c is '"' or '*' or '<' or '>' or '?' or '|' || (c == ':' && !(i == 1 && IsAsciiLetter(path[0]))))
            {
                return "holds a character a Windows file name cannot hold.";
            }
        }

        return null;
    }

    // string.Replace(string, string, StringComparison) is missing from netstandard2.0.
    private static string ReplaceOrdinal(string text, string oldValue, string newValue)
    {
        var at = text.IndexOf(oldValue, StringComparison.Ordinal);
        while (at >= 0)
        {
            text = text.Substring(0, at) + newValue + text.Substring(at + oldValue.Length);
            at = text.IndexOf(oldValue, at + newValue.Length, StringComparison.Ordinal);
        }

        return text;
    }

    private static bool IsSeparator(char c) => c is '/' or '\\';

    private static bool IsAsciiLetter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

    // The last part of the path as written, never through Path, which throws for some names on .NET Framework.
    private static string FileName(string path)
    {
        var start = path.Length;
        while (start > 0 && path[start - 1] != Path.DirectorySeparatorChar && path[start - 1] != Path.AltDirectorySeparatorChar)
        {
            start--;
        }

        return path.Substring(start);
    }

    // Boss is Boss2 and Level1 is Level2: a trailing number counts up from 2, keeping its zero padding (Shot09 is Shot10).
    private static string NextNumbered(string name)
    {
        var start = name.Length;
        while (start > 0 && name[start - 1] is >= '0' and <= '9')
        {
            start--;
        }

        if (start == name.Length)
        {
            return name + "2";
        }

        var digits = name.Substring(start).ToCharArray();
        do
        {
            var i = digits.Length - 1;
            while (i >= 0 && digits[i] == '9')
            {
                digits[i--] = '0';
            }

            if (i < 0)
            {
                return name.Substring(0, start) + "1" + new string(digits);
            }

            digits[i]++;
        }
        while (IsBelowTwo(digits));

        return name.Substring(0, start) + new string(digits);
    }

    private static bool IsBelowTwo(char[] digits)
    {
        for (var i = 0; i < digits.Length - 1; i++)
        {
            if (digits[i] != '0')
            {
                return false;
            }
        }

        return digits[digits.Length - 1] < '2';
    }

    // Null when the runtime cannot make a full path of it (a name too long, a ':' past the drive on .NET Framework).
    private string? FullPathOf(string path)
    {
        try
        {
            return Path.GetFullPath(Path.Combine(BaseDirectory, path));
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private string KeyOf(string path) => FullPathOf(path) ?? path;

    private LoadedFile Load(string path, string? fullPath)
    {
        if (loaded.TryGetValue(fullPath ?? path, out var file))
        {
            return file;
        }

        if (fullPath is null)
        {
            file = new LoadedFile(null, TokenReferenceErrorKind.UnreadableFile, "cannot be read: this system has no full path for it.", null);
        }
        else
        {
            try
            {
                using var stream = open(fullPath);
                var tokens = new TokenSet();
                tokens.AddLayer(TokenDocument.Load(stream, new TokenLoadOptions { SourcePath = fullPath }));
                file = new LoadedFile(tokens, TokenReferenceErrorKind.UnreadableFile, null, null);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                file = new LoadedFile(null, TokenReferenceErrorKind.MissingFile, "does not exist.", null);
            }
            catch (Exception exception) when (IsReadFailure(exception))
            {
                file = new LoadedFile(null, TokenReferenceErrorKind.UnreadableFile, "cannot be read: " + exception.Message, fullPath);
            }
        }

        loaded.Add(fullPath ?? path, file);
        return file;
    }

    private bool TryResolve<T>(TokenReference reference, string? type, TryRead<T> read, out T value, [NotNullWhen(false)] out TokenReferenceError? error)
    {
        ArgumentNullException.ThrowIfNull(reference);
        value = default!;
        if (!files.TryGetValue(reference.Alias, out var path))
        {
            error = new TokenReferenceError(TokenReferenceErrorKind.UnknownAlias, reference, null, "No token file has the alias '" + reference.Alias + "' (" + reference.ReferenceText + ").");
            return false;
        }

        var fullPath = FullPathOf(path);
        var filePath = fullPath ?? path;
        var file = Load(path, fullPath);
        if (file.Tokens is not { } tokens)
        {
            // The message names the file as the content file wrote it; an exception's message can hold the full local path
            // (a user name, the folder layout), and errors are shown and logged.
            var failure = file.FailureFullPath is { } failed ? ReplaceOrdinal(file.Failure!, failed, path) : file.Failure;
            error = new TokenReferenceError(file.FailureKind, reference, filePath, "Token file '" + path + "' " + failure + " (" + reference.ReferenceText + ")");
            return false;
        }

        if (read(tokens, reference.Path, out value))
        {
            error = null;
            return true;
        }

        if (tokens.TryGetInfo(reference.Path, out var info) && !info.IsGroup)
        {
            if (info.IsInError)
            {
                var tokenError = FindError(tokens, reference.Path);
                error = new TokenReferenceError(TokenReferenceErrorKind.TokenInError, reference, filePath,
                    "Token '" + reference.Path + "' in '" + path + "' is in error" + (tokenError is null ? "." : ": " + tokenError.Message), tokenError);
                return false;
            }

            var problem = info.Type != type || type != "number" ? "is a " + (info.Type ?? "token of unknown type") + ", not a " + type + "."
                : typeof(T) == typeof(int) && tokens.TryGetDouble(reference.Path, out var number) && Math.Floor(number) != number
                    ? "is a number that is not a whole number, so not an Int32."
                    : "is a number out of range for " + typeof(T).Name + ".";
            error = new TokenReferenceError(TokenReferenceErrorKind.WrongType, reference, filePath,
                "Token '" + reference.Path + "' in '" + path + "' " + problem, actualType: info.Type);
            return false;
        }

        if (FindError(tokens, null) is { } fileError)
        {
            error = new TokenReferenceError(TokenReferenceErrorKind.UnreadableFile, reference, filePath,
                "Token file '" + path + "' is not a token file: " + fileError.Message, fileError);
            return false;
        }

        error = new TokenReferenceError(TokenReferenceErrorKind.MissingToken, reference, filePath,
            "Token file '" + path + "' has no token '" + reference.Path + "'" + (info is null ? "." : "; it is a group."));
        return false;
    }

    private static TokenError? FindError(TokenSet tokens, string? path)
    {
        foreach (var error in tokens.Errors)
        {
            if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
            {
                return error;
            }
        }

        return null;
    }

    // Failure is the message after the file's name; FailureFullPath is the full path an exception's message may hold.
    private sealed class LoadedFile(TokenSet? tokens, TokenReferenceErrorKind failureKind, string? failure, string? failureFullPath)
    {
        public TokenSet? Tokens { get; } = tokens;

        public TokenReferenceErrorKind FailureKind { get; } = failureKind;

        public string? Failure { get; } = failure;

        public string? FailureFullPath { get; } = failureFullPath;
    }
}

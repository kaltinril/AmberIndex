using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AmberIndex;

/// <summary>
/// Watches a directory for changes to the files a <see cref="TokenSet"/>'s layers were loaded from (matched by
/// <see cref="TokenDocument.SourcePath"/>) and flags those layers; <see cref="TokenSet.ApplyPendingChanges"/> then re-reads
/// them on the caller's thread. The watcher's own thread only flags: it reads no file and raises no event.
/// </summary>
/// <remarks>
/// Optional: nothing else in AmberIndex depends on it, and <see cref="TokenSet.Reload(int, Stream)"/> is the hot-reload path
/// where there is no file system to watch (the browser, Unity's WebGL, mobile and console players). Rapid saves coalesce
/// into one flag, and an editor that saves by writing a temporary file and renaming it is seen through the rename. Layers
/// added to the set later with a matching <see cref="TokenDocument.SourcePath"/> are picked up.
/// </remarks>
#if !NET
#pragma warning disable CA1418 // netstandard2.0 carries no platform list to check names against; the net10.0 build checks them
#endif
[UnsupportedOSPlatform("browser")]
[UnsupportedOSPlatform("ios")]
[UnsupportedOSPlatform("tvos")]
#if !NET
#pragma warning restore CA1418
#endif
public sealed class TokenFileWatcher : IDisposable
{
    private readonly TokenSet tokens;
    private readonly FileSystemWatcher watcher;
    private readonly StringComparison comparison;
    private readonly string directory;

    /// <summary>Starts watching <paramref name="directory"/> and its subdirectories for the files of the set's layers.</summary>
    /// <param name="tokens">The set whose layers are watched.</param>
    /// <param name="directory">The directory; a relative path resolves against the current directory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tokens"/> or <paramref name="directory"/> is <see langword="null"/>.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="directory"/> does not exist.</exception>
    /// <exception cref="InvalidOperationException">
    /// No layer's <see cref="TokenDocument.SourcePath"/> lies inside <paramref name="directory"/>, so the watcher would never
    /// fire; a mistyped directory fails here, at startup.
    /// </exception>
    /// <exception cref="PlatformNotSupportedException">The runtime cannot watch files.</exception>
    public TokenFileWatcher(TokenSet tokens, string directory)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(directory);
        this.tokens = tokens;
        this.directory = Path.GetFullPath(directory);
        if (!Directory.Exists(this.directory))
        {
            throw new DirectoryNotFoundException($"The directory '{this.directory}' does not exist.");
        }

        // Windows and macOS file systems are case-insensitive by default; others compare as written.
        comparison = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        var mapped = false;
        foreach (var document in tokens.Layers)
        {
            if (FileOf(document) is { } file && IsInside(file))
            {
                tokens.Watch(document, Opener(file));
                mapped = true;
            }
        }

        if (!mapped)
        {
            throw new InvalidOperationException($"No layer of the token set was loaded from a file inside '{this.directory}' (TokenDocument.SourcePath), so the watcher would never fire.");
        }

        watcher = new FileSystemWatcher(this.directory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        // The event's name is relative to the watched directory, so the path is rebuilt from the directory as given: a
        // watcher may report the full path in another form (macOS reports /private/var for /var).
        watcher.Changed += (_, e) => OnFile(e.Name);
        watcher.Created += (_, e) => OnFile(e.Name);
        watcher.Deleted += (_, e) => OnFile(e.Name);
        watcher.Renamed += (_, e) => OnFile(e.Name);
        watcher.EnableRaisingEvents = true;
    }

    // Raised on the watcher's thread after a file event was handled; a test waits on it instead of sleeping.
    internal event Action<string>? Flagged;

    /// <summary>Stops watching. Calling it again does nothing.</summary>
    public void Dispose() => watcher.Dispose();

    private static string? FileOf(TokenDocument document) => document.SourcePath is { } path ? Path.GetFullPath(path) : null;

    private static Func<Stream> Opener(string file) =>
        () => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private bool IsInside(string file) =>
        file.StartsWith(directory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? directory : directory + Path.DirectorySeparatorChar, comparison);

    // Flags every layer loaded from the file; touches nothing else (design, Threading).
    private void OnFile(string? name)
    {
        if (name is null)
        {
            return;
        }

        var path = Path.GetFullPath(Path.Combine(directory, name));
        foreach (var document in tokens.Layers)
        {
            if (FileOf(document) is { } file && string.Equals(file, path, comparison))
            {
                tokens.Flag(tokens.Watch(document, Opener(file)));
            }
        }

        Flagged?.Invoke(path);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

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
/// added to the set later with a matching <see cref="TokenDocument.SourcePath"/> are picked up. Only layers whose file lies
/// inside the directory are watched, and no other file is ever read. When the directory is deleted and created again, it
/// is watched again and every watched layer is flagged, so a file written in between is read.
/// </remarks>
// The one place the core uses FileSystemWatcher, which BannedSymbols.txt bans everywhere else: watching is optional and
// lives here alone, so Reload stays the portable path (public API draft 1.9; project_decisions.md, Architecture).
#pragma warning disable RS0030
#if !NET
#pragma warning disable CA1418 // netstandard2.0 carries no platform list to check names against; the net10.0 build checks them
#endif
[UnsupportedOSPlatform("browser")]
[UnsupportedOSPlatform("ios")]
[UnsupportedOSPlatform("tvos")]
[SupportedOSPlatform("maccatalyst")]
#if !NET
#pragma warning restore CA1418
#endif
public sealed class TokenFileWatcher : IDisposable
{
    private readonly TokenSet tokens;
    // Replaced, never switched off and on, when the directory is watched again (Rewatch), so no change falls in a gap; read
    // and written under watchLock, except by its own event handlers.
    private FileSystemWatcher watcher;

    // Watches the directory's parent for the directory itself, so a deleted directory created again is watched again; null
    // for a root directory, or where the parent cannot be watched (then a deleted directory stays unwatched).
    private readonly FileSystemWatcher? parent;
    private readonly object watchLock = new();
    private readonly StringComparison comparison;
    private readonly string directory;
    private readonly object registeredLock = new();
    private readonly List<TokenDocument> registered = [];
    private volatile bool disposed;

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

        var mapped = new List<(TokenDocument Document, string File)>();
        foreach (var document in tokens.Layers)
        {
            if (FileOf(document) is { } file && IsWatchable(file))
            {
                mapped.Add((document, file));
            }
        }

        if (mapped.Count == 0)
        {
            throw new InvalidOperationException($"No layer of the token set was loaded from a file inside '{this.directory}' (TokenDocument.SourcePath), so the watcher would never fire.");
        }

        // The watcher first, so a runtime that cannot watch fails before anything is registered with the set.
        watcher = NewWatcher();
        try
        {
            foreach (var (document, file) in mapped)
            {
                Register(document, file);
            }

            watcher.EnableRaisingEvents = true;
            parent = WatchParent();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // Raised after a file event was handled, or a layer flagged by FlagAll, with the file's path; a test waits on it
    // instead of sleeping. A change the old watcher saw but had not delivered when Rewatch replaced it is flagged by the
    // FlagAll that follows, so it raises this too.
    internal event Action<string>? Flagged;

    // Raised once the watcher watches its directory again after losing it; a test waits on it.
    internal event Action? Rewatched;

    /// <summary>Stops watching and removes the watcher's layers from the set's pending sources. Calling it again does nothing.</summary>
    public void Dispose()
    {
        // Disposed outside the lock: disposing a watcher can wait for its running event handler, which may be waiting
        // for the lock in Rewatch.
        FileSystemWatcher current;
        lock (watchLock)
        {
            disposed = true;
            current = watcher;
        }

        parent?.Dispose();
        current.Dispose();

        lock (registeredLock)
        {
            foreach (var document in registered)
            {
                tokens.Unwatch(document);
            }

            registered.Clear();
        }
    }

    // Flags every layer whose file lies inside the directory (after the watcher reported lost events). Never throws.
    internal void FlagAll()
    {
        foreach (var document in tokens.Layers)
        {
            if (FileOf(document) is { } file && IsWatchable(file))
            {
                tokens.Flag(Register(document, file));
                Flagged?.Invoke(file);
            }
        }
    }

    // A layer's file as a full path, or null when it has none or its path cannot be normalized (Path.GetFullPath throws for
    // some characters on net48 only, so this keeps both targets alike and never throws).
    private static string? FileOf(TokenDocument document)
    {
        if (document.SourcePath is not { } path)
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static Func<Stream> Opener(string file) =>
        () => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private PendingSource Register(TokenDocument document, string file)
    {
        lock (registeredLock)
        {
            if (disposed)
            {
                // An event that was in flight when the watcher was disposed: hand back a source that is not registered.
                return new PendingSource(document, Opener(file)) { File = file, Detached = true };
            }

            if (!registered.Contains(document))
            {
                registered.Add(document);
            }
        }

        return tokens.Watch(document, Opener(file), file);
    }

    private FileSystemWatcher NewWatcher()
    {
        var watching = new FileSystemWatcher(directory);
        try
        {
            watching.IncludeSubdirectories = true;
            watching.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime;

            // The event's name is relative to the watched directory, so the path is rebuilt from the directory as given: a
            // watcher may report the full path in another form (macOS reports /private/var for /var). A replaced watcher's
            // late events are handled too; a flag twice is one flag.
            watching.Changed += (_, e) => OnFile(e.Name);
            watching.Created += (_, e) => OnFile(e.Name);
            watching.Deleted += (_, e) => OnFile(e.Name);
            watching.Renamed += (_, e) =>
            {
                OnFile(e.OldName);
                OnFile(e.Name);
            };

            // Lost events (an overflowed buffer, or the directory gone): any mapped file may have changed, and the watcher may
            // have stopped. A replaced watcher's error is about a directory already watched again, so it is ignored.
            watching.Error += (sender, _) =>
            {
                if (ReferenceEquals(sender, Volatile.Read(ref watcher)))
                {
                    FlagAll();
                    Rewatch();
                }
            };
            return watching;
        }
        catch
        {
            watching.Dispose();
            throw;
        }
    }

    // A watcher on the parent directory that sees the watched directory created (or renamed into place) again.
    private FileSystemWatcher? WatchParent()
    {
        var trimmed = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Path.GetDirectoryName(trimmed) is not { Length: > 0 } above)
        {
            return null;
        }

        FileSystemWatcher? watching = null;
        try
        {
            watching = new FileSystemWatcher(above, Path.GetFileName(trimmed))
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.DirectoryName,
            };
            watching.Created += (_, _) => Rewatch();
            watching.Renamed += (_, _) => Rewatch();
            watching.Error += (_, _) => Rewatch();
            watching.EnableRaisingEvents = true;
            return watching;
        }
        catch (Exception exception) when (IsWatchFailure(exception))
        {
            watching?.Dispose();
            return null;
        }
    }

    // Watches the directory again after losing it (the directory deleted and created again, or the watcher's error): a new
    // watcher is running before the old one stops, so a change at any moment is seen by one of them, and every watched
    // layer is then flagged for what changed while the directory was gone. Runs on a watcher's thread, so never throws;
    // while the directory is missing it does nothing, and the parent watcher calls it again when the directory is back.
    private void Rewatch()
    {
        FileSystemWatcher old;
        lock (watchLock)
        {
            if (disposed || !Directory.Exists(directory))
            {
                return;
            }

            FileSystemWatcher? fresh = null;
            try
            {
                fresh = NewWatcher();
                fresh.EnableRaisingEvents = true;
            }
            catch (Exception exception) when (IsWatchFailure(exception))
            {
                fresh?.Dispose();
                return;
            }

            old = watcher;
            Volatile.Write(ref watcher, fresh);
        }

        // Outside the lock, like Dispose: disposing the old watcher can wait for its own running handler.
        old.Dispose();
        FlagAll();
        Rewatched?.Invoke();
    }

    private static bool IsWatchFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or ObjectDisposedException
            or InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception;

    // A file the watcher watches: inside the directory, and reached without following a link (accepted by default,
    // 2026-11-30: symbolic links are not followed), so the watcher never reads a file a link inside the directory points
    // at, wherever that is.
    private bool IsWatchable(string file) => IsInside(file) && !ThroughLink(file);

    // Whether the file, or a folder between it and the watched directory, is a link. On net10.0 that is a symbolic link or
    // a junction (FileSystemInfo.LinkTarget); netstandard2.0 has no such test, so there any reparse point counts, which on
    // Windows includes cloud placeholders such as OneDrive's. A part that does not exist (the file deleted) is no link.
    private bool ThroughLink(string file)
    {
        var top = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length;
        for (var part = file; part.Length > top; part = Path.GetDirectoryName(part) ?? string.Empty)
        {
            try
            {
#if NET
                FileSystemInfo info = Directory.Exists(part) ? new DirectoryInfo(part) : new FileInfo(part);
                if (info.Exists && info.LinkTarget is not null)
                {
                    return true;
                }
#else
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
#endif
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
            }
        }

        return false;
    }

    private bool IsInside(string file) =>
        file.StartsWith(directory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? directory : directory + Path.DirectorySeparatorChar, comparison);

    // Flags every layer loaded from the file; touches nothing else (design, Threading). Runs on the watcher's thread, where
    // an exception would end the process, so nothing escapes it.
    private void OnFile(string? name)
    {
        if (name is null)
        {
            return;
        }

        string path;
        try
        {
            path = Path.GetFullPath(Path.Combine(directory, name));
            foreach (var document in tokens.Layers)
            {
                if (FileOf(document) is { } file && string.Equals(file, path, comparison) && !ThroughLink(file))
                {
                    tokens.Flag(Register(document, file));
                }
            }
        }
        catch (Exception exception) when (TokenSet.IsReadFailure(exception))
        {
            // A name that cannot be a path: no layer was loaded from it.
            return;
        }

        Flagged?.Invoke(path);
    }
}
#pragma warning restore RS0030

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using Microsoft.Win32.SafeHandles;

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
/// inside the directory (directly in it, when subdirectories are not watched) are watched. Links are not followed: a layer whose file, or a folder between it and the directory,
/// is a symbolic link, a junction or any other reparse point (on Windows that includes cloud placeholders such as
/// OneDrive's) is not watched, and the check runs again when the file is opened for
/// <see cref="TokenSet.ApplyPendingChanges"/>, which reports a refused file as <see cref="TokenErrorKind.ReadFailed"/>. On
/// Windows the opened file must also resolve, every link followed, inside the directory, and it is read from that same
/// handle. Other systems have no portable way to name an open file's path, so there a folder replaced by a symbolic link
/// in the instant between that check and the open can still be followed. When the directory is deleted and created again,
/// it is watched again and every watched layer is flagged, so a file written in between is read. When the system reports
/// lost events (an overflowed buffer, or no file watches left, as Linux's inotify limit gives), every watched layer is
/// flagged and the directory is watched again; after three such reports in a row with no change to a layer seen between
/// them, the watcher flags the layers but keeps watching as it is, so a system out of file watches cannot make it loop, and
/// a file in a folder the system could not watch is then not seen. A change to a layer seen, or the directory created
/// again, makes the next report watch again. Watching without subdirectories needs a single file watch.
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
    // How many errors in a row are answered by watching the directory again (errors).
    private const int MaxRewatches = 3;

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
    private readonly bool includeSubdirectories;
    private readonly object registeredLock = new();
    private readonly List<TokenDocument> registered = [];
    private volatile bool disposed;

    // Errors in a row since a layer's change was last seen or the directory was created again. A system out of file
    // watches (Linux's inotify limit) makes each new watcher report an error at once, so watching again on every error
    // would loop. Changed with Interlocked only.
    private int errors;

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
        : this(tokens, directory, includeSubdirectories: true)
    {
    }

    /// <summary>
    /// Starts watching <paramref name="directory"/>, and its subdirectories when <paramref name="includeSubdirectories"/> is
    /// <see langword="true"/>, for the files of the set's layers.
    /// </summary>
    /// <param name="tokens">The set whose layers are watched.</param>
    /// <param name="directory">The directory; a relative path resolves against the current directory.</param>
    /// <param name="includeSubdirectories">
    /// Whether the files of subdirectories are watched too. With <see langword="false"/> only the layers whose file lies
    /// directly in <paramref name="directory"/> are watched, and the system watches one directory however many folders lie
    /// under it, so a large folder (a home or downloads folder) does not use up the system's file watches.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="tokens"/> or <paramref name="directory"/> is <see langword="null"/>.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="directory"/> does not exist.</exception>
    /// <exception cref="InvalidOperationException">
    /// No layer's <see cref="TokenDocument.SourcePath"/> lies inside <paramref name="directory"/> (directly in it, when
    /// <paramref name="includeSubdirectories"/> is <see langword="false"/>), so the watcher would never fire; a mistyped
    /// directory fails here, at startup.
    /// </exception>
    /// <exception cref="PlatformNotSupportedException">The runtime cannot watch files.</exception>
    public TokenFileWatcher(TokenSet tokens, string directory, bool includeSubdirectories)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(directory);
        this.tokens = tokens;
        this.directory = Path.GetFullPath(directory);
        this.includeSubdirectories = includeSubdirectories;
        if (!Directory.Exists(this.directory))
        {
            throw new DirectoryNotFoundException($"The directory '{this.directory}' does not exist.");
        }

        // Windows and macOS file systems are case-insensitive by default; others compare as written.
        comparison = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        var mapped = new List<(TokenDocument Document, string File)>();
        var linked = 0;
        foreach (var document in tokens.Layers)
        {
            if (FileOf(document) is not { } file || !IsInside(file))
            {
                continue;
            }

            if (ThroughLink(file))
            {
                linked++;
            }
            else
            {
                mapped.Add((document, file));
            }
        }

        if (mapped.Count == 0)
        {
            throw new InvalidOperationException(linked > 0
                ? $"No layer of the token set can be watched in '{this.directory}': every layer loaded from a file inside it ({linked.ToString(CultureInfo.InvariantCulture)}) is reached through a link (a symbolic link, a junction, or a cloud placeholder such as a OneDrive file not kept on the device), which the watcher never reads through."
                : $"No layer of the token set was loaded from a file inside '{this.directory}' (TokenDocument.SourcePath), so the watcher would never fire.");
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

    // Opens a layer's file for ApplyPendingChanges. The folders can change between the flag and the open (a folder renamed
    // and a link put in its place), so the open checks again; a refusal is an IOException, which the set reports as
    // ReadFailed.
    private Func<Stream> Opener(string file) => () =>
    {
        if (ThroughLink(file))
        {
            throw new IOException("The file is reached through a link, which the watcher does not follow.");
        }

        return OpenInside(file, directory);
    };

    // Opens the file and, on Windows, refuses it unless the handle's final path (every link followed) lies inside the
    // directory's, then reads from that same handle, so a link that appears between ThroughLink and the open is refused too.
    internal static FileStream OpenInside(string file, string directory)
    {
        var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !FinalPaths.IsInside(stream.SafeFileHandle, directory))
        {
            stream.Dispose();
            throw new IOException("The file opened resolves outside the watched directory.");
        }

        return stream;
    }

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

            // Inside the lock, as Dispose unwatches inside it (the same order, this lock then the set's), so a Dispose
            // between the check above and this call cannot leave the source registered with the set.
            return tokens.Watch(document, Opener(file), file);
        }
    }

    private FileSystemWatcher NewWatcher()
    {
        var watching = new FileSystemWatcher(directory);
        try
        {
            watching.IncludeSubdirectories = includeSubdirectories;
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

            watching.Error += (sender, _) => OnError(sender);
            return watching;
        }
        catch
        {
            watching.Dispose();
            throw;
        }
    }

    // Reports an error from the current watcher, as a watcher that lost events does; for tests.
    internal void RaiseError() => OnError(Volatile.Read(ref watcher));

    // Lost events (an overflowed buffer, a watch limit reached, or the directory gone): any mapped file may have changed,
    // and the watcher may have stopped. A replaced watcher's error is about a directory already watched again, so it is
    // ignored.
    private void OnError(object? sender)
    {
        if (ReferenceEquals(sender, Volatile.Read(ref watcher)))
        {
            FlagAll();
            RewatchAfterError();
        }
    }

    // Watches the directory again after an error, unless MaxRewatches errors came in a row; then the current watcher stays,
    // still delivering what it can, and only a layer's change seen or the directory created again re-arms it.
    private void RewatchAfterError()
    {
        if (Volatile.Read(ref errors) < MaxRewatches && Interlocked.Increment(ref errors) <= MaxRewatches)
        {
            Rewatch();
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
            watching.Created += (_, _) => RewatchCreated();
            watching.Renamed += (_, _) => RewatchCreated();
            watching.Error += (_, _) => RewatchAfterError();
            watching.EnableRaisingEvents = true;
            return watching;
        }
        catch (Exception exception) when (IsWatchFailure(exception))
        {
            watching?.Dispose();
            return null;
        }
    }

    // The directory was created (or renamed into place) again: a new directory, so earlier errors no longer count.
    private void RewatchCreated()
    {
        Interlocked.Exchange(ref errors, 0);
        Rewatch();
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

    // A file the watcher watches: inside the directory, and reached without following a link (symbolic links are not
    // followed), so the watcher never reads a file a link inside the directory points at, wherever that is.
    private bool IsWatchable(string file) => IsInside(file) && !ThroughLink(file);

    // Whether the file, or a folder between it and the watched directory, is a link: any reparse point, on both targets. On
    // net10.0 FileSystemInfo.LinkTarget names a symbolic link's or junction's target, but it is null for a junction whose
    // target cannot be read (a deny entry on the link itself) as for a cloud placeholder, so a reparse point with no target
    // counts too, failing closed. A part that does not exist (the file deleted) is no link.
    private bool ThroughLink(string file)
    {
        var top = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length;
        for (var part = file; part.Length > top; part = Path.GetDirectoryName(part) ?? string.Empty)
        {
            try
            {
#if NET
                FileSystemInfo info = Directory.Exists(part) ? new DirectoryInfo(part) : new FileInfo(part);
                if (info.Exists && (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0))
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

    private bool IsInside(string file)
    {
        var root = directory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? directory : directory + Path.DirectorySeparatorChar;
        if (!file.StartsWith(root, comparison))
        {
            return false;
        }

        var segments = file.Substring(root.Length).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!includeSubdirectories && segments.Length > 1)
        {
            return false;
        }

        // Path.GetFullPath leaves . and .. in a device path (\\?\ or \\.\) as written, where they could climb out.
        foreach (var segment in segments)
        {
            if (segment is "." or "..")
            {
                return false;
            }
        }

        return true;
    }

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
                    Interlocked.Exchange(ref errors, 0);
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

    // The final path of an open file or folder (GetFinalPathNameByHandle), every link followed, to check where an opened file
    // really is. The arguments are pointers and integers, and the handles are SafeFileHandle, which the built-in marshalling
    // supports without generated code (Native AOT, trimming); SafeFileHandle itself is not blittable.
    [SupportedOSPlatform("windows")]
    private static class FinalPaths
    {
        private const uint ReadAttributes = 0x80;
        private const uint ShareAll = 0x7;
        private const uint OpenExisting = 3;
        private const uint BackupSemantics = 0x02000000;

        // Whether the file's final path lies inside the directory's; false when either cannot be found, so it fails closed.
        public static bool IsInside(SafeFileHandle file, string directory)
        {
            using var folder = OpenFolder(directory);
            if (folder.IsInvalid || FinalPath(file) is not { } path || FinalPath(folder) is not { } root)
            {
                return false;
            }

            var separator = Path.DirectorySeparatorChar;
            return path.StartsWith(root.TrimEnd(separator) + separator, StringComparison.OrdinalIgnoreCase);
        }

        // A folder handle that allows reading attributes only, opened by its device path so a long path needs no opt-in.
        private static SafeFileHandle OpenFolder(string directory)
        {
            var separator = Path.DirectorySeparatorChar.ToString();
            var unc = separator + separator;
            var device = directory.StartsWith(unc + "?" + separator, StringComparison.Ordinal) || directory.StartsWith(unc + "." + separator, StringComparison.Ordinal) ? directory
                : directory.StartsWith(unc, StringComparison.Ordinal) ? unc + "?" + separator + "UNC" + separator + directory.Substring(2)
                : unc + "?" + separator + directory;
            var name = Marshal.StringToHGlobalUni(device);
            try
            {
                return CreateFileW(name, ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
            }
            finally
            {
                Marshal.FreeHGlobal(name);
            }
        }

        private static string? FinalPath(SafeFileHandle handle)
        {
            // The first call's buffer fits most paths; a longer one returns the length it needs, so a second call fits it.
            var length = 512u;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var buffer = Marshal.AllocHGlobal((int)length * sizeof(char));
                try
                {
                    var written = GetFinalPathNameByHandleW(handle, buffer, length, 0);
                    if (written == 0)
                    {
                        return null;
                    }

                    if (written < length)
                    {
                        return Marshal.PtrToStringUni(buffer, (int)written);
                    }

                    length = written;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }

            return null;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern SafeFileHandle CreateFileW(IntPtr fileName, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, IntPtr buffer, uint length, uint flags);
    }
}
#pragma warning restore RS0030

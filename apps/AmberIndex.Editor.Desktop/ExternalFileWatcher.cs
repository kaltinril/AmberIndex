namespace AmberIndex.Editor.Desktop;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// Watches the open layers' files for changes made outside the editor (F19.7) through the library: a second
/// <see cref="TokenSet"/> holds each file as it is on disk (<see cref="TokenDocument.LoadFile(string, TokenLoadOptions)"/>,
/// so <see cref="TokenDocument.SourcePath"/> names it), one <see cref="TokenFileWatcher"/> per folder flags the files that
/// change, and <see cref="PollAsync"/>, called on the UI thread on a timer, re-reads them with
/// <see cref="TokenSet.ApplyPendingChanges"/> and hands each changed file's bytes, or its absence, to the editor, which
/// decides (<see cref="EditorViewModel.ApplyExternalChangeAsync"/>). What is watched follows the open layers: a layer
/// added, removed or saved as another file reads them again, a reorder does not.
/// </summary>
[UnsupportedOSPlatform("browser")]
internal sealed class ExternalFileWatcher : IDisposable
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly EditorViewModel editor;
    private readonly Func<EditorLayer, byte[]?, Task<ExternalChange>> apply;
    private readonly List<TokenFileWatcher> watchers = [];
    private List<Entry> entries = [];
    private List<(EditorLayer Layer, string Path)> watchedFiles = [];
    private TokenSet disk = new();
    private bool layersChanged = true;
    private bool diskErrorsChanged;
    private bool polling;
    private bool disposed;

    /// <param name="editor">The editor whose layers' files are watched.</param>
    /// <param name="apply">Applies what a layer's file now holds, or <see langword="null"/> when it is gone, and says what it did.</param>
    public ExternalFileWatcher(EditorViewModel editor, Func<EditorLayer, byte[]?, Task<ExternalChange>> apply)
    {
        this.editor = editor;
        this.apply = apply;
        editor.PropertyChanged += OnEditorChanged;
    }

    // Makes the watcher of one folder; a test makes its own to wait on what it flags.
    internal Func<TokenSet, string, TokenFileWatcher> NewWatcher { get; init; } = static (set, folder) => new TokenFileWatcher(set, folder);

    /// <summary>
    /// Re-reads the files flagged since the last call and applies each changed one; with nothing flagged it re-reads
    /// nothing. While an answer is awaited (a reload question), later calls return at once.
    /// </summary>
    /// <returns>A task that completes once every change seen has been applied.</returns>
    public async Task PollAsync()
    {
        if (disposed || polling)
        {
            return;
        }

        polling = true;
        try
        {
            if (layersChanged)
            {
                Watch();
            }

            disk.ApplyPendingChanges();

            // A read failure appearing or clearing (a file deleted, or back) changes no document; every file is looked at.
            var lookAtAll = diskErrorsChanged;
            diskErrorsChanged = false;
            // The list is replaced, never changed, and looks never overlap, so this one stays as it is while it is walked.
            foreach (var entry in entries)
            {
                if (entry.Document is null)
                {
                    // Gone when the layers were last watched: watched again once it is back.
                    if (File.Exists(entry.Path))
                    {
                        layersChanged = true;
                    }
                    else if (entry.Pending)
                    {
                        entry.Pending = await apply(entry.Layer, null).ConfigureAwait(true) == ExternalChange.Busy;
                    }

                    continue;
                }

                if (entry.Pending || lookAtAll || entry.Document.Version != entry.AppliedVersion)
                {
                    var version = entry.Document.Version;
                    var content = File.Exists(entry.Path) ? entry.Document.ToUtf8Bytes() : null;
                    entry.Pending = await apply(entry.Layer, content).ConfigureAwait(true) == ExternalChange.Busy;
                    entry.AppliedVersion = version;
                }
            }
        }
        finally
        {
            polling = false;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        disposed = true;
        editor.PropertyChanged -= OnEditorChanged;
        StopWatching();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Opening, closing, adding, removing, reordering and saving a layer as another file all raise Layers; only a
        // change of which layers have which files needs them read again.
        if (e.PropertyName == nameof(EditorViewModel.Layers) && !SameFiles(Files(), watchedFiles))
        {
            layersChanged = true;
        }
    }

    private List<(EditorLayer Layer, string Path)> Files()
    {
        var files = new List<(EditorLayer, string)>();
        foreach (var layer in editor.Layers)
        {
            if (layer.File is FilePath file)
            {
                files.Add((layer, file.Full));
            }
        }

        return files;
    }

    private static bool SameFiles(List<(EditorLayer Layer, string Path)> now, List<(EditorLayer Layer, string Path)> watched) =>
        now.Count == watched.Count && now.TrueForAll(watched.Contains);

    // Reads every open layer's file as it is now, each compared with the editor's on the next look, and watches their
    // folders: one watcher per folder, none inside another's, as each watches its subfolders too.
    private void Watch()
    {
        layersChanged = false;
        StopWatching();
        disk = new TokenSet();
        disk.ErrorsChanged += _ => diskErrorsChanged = true;
        var next = new List<Entry>();
        watchedFiles = Files();
        foreach (var (layer, path) in watchedFiles)
        {
            var entry = new Entry(layer, path);
            try
            {
                entry.Document = TokenDocument.LoadFile(path, new TokenLoadOptions { MaxFileSize = EditorViewModel.MaxFileSize });
                disk.AddLayer(entry.Document);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // Gone: said once, and watched again when it is back.
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Not readable now (locked, no permission): not watched until a layer is added, removed or saved as
                // another file.
                continue;
            }

            next.Add(entry);
        }

        entries = next;
        var folders = new List<string>();
        foreach (var entry in next)
        {
            if (entry.Document is not null && Path.GetDirectoryName(entry.Path) is { } folder && !folders.Exists(f => string.Equals(f, folder, PathComparison)))
            {
                folders.Add(folder);
            }
        }

        folders.Sort((a, b) => a.Length.CompareTo(b.Length));
        var watched = new List<string>();
        foreach (var folder in folders)
        {
            if (watched.Exists(outer => IsInside(folder, outer)))
            {
                continue;
            }

            try
            {
                watchers.Add(NewWatcher(disk, folder));
                watched.Add(folder);
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException
                or PlatformNotSupportedException)
            {
                // A folder that cannot be watched (gone, even between the watcher's check and its start, reached through a
                // link, or the system cannot watch): its files are not reloaded, and the other folders are still watched.
            }
        }
    }

    private void StopWatching()
    {
        foreach (var watcher in watchers)
        {
            watcher.Dispose();
        }

        watchers.Clear();
    }

    private static bool IsInside(string folder, string outer)
    {
        var prefix = outer.EndsWith(Path.DirectorySeparatorChar) ? outer : outer + Path.DirectorySeparatorChar;
        return folder.StartsWith(prefix, PathComparison);
    }

    private sealed class Entry(EditorLayer layer, string path)
    {
        public EditorLayer Layer { get; } = layer;

        public string Path { get; } = path;

        // The file as last read from disk; null while it is gone.
        public TokenDocument? Document { get; set; }

        // The version of Document last handed to the editor; -1 until the first look, which compares the file read when
        // the layers were watched with the editor's, so a change made before watching began is seen too.
        public int AppliedVersion { get; set; } = -1;

        // Whether the editor asked to be told again (it was busy), or a gone file has not been reported yet.
        public bool Pending { get; set; } = true;
    }
}

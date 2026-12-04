namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The desktop's recent files: most recent first, at most ten, each file once (compared by the given comparer: ignoring
/// case on Windows and macOS), kept in an <see cref="ISettingsStore"/> and flushed on each change. The browser has no
/// recent files: a browser gives a page no path it could open again.
/// </summary>
public sealed class RecentFiles
{
    /// <summary>The most files the list keeps.</summary>
    public const int Capacity = 10;

    /// <summary>The settings key the list is kept under.</summary>
    public const string Key = "recentFiles";

    private readonly ISettingsStore store;
    private readonly StringComparer comparer;
    private readonly List<string> paths;

    /// <summary>Reads the list from the store.</summary>
    /// <param name="store">Where the list is kept; each change is written to it and flushed.</param>
    /// <param name="comparer">How paths are compared; <see langword="null"/> for <see cref="DefaultComparer"/>.</param>
    public RecentFiles(ISettingsStore store, StringComparer? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        this.store = store;
        this.comparer = comparer ?? DefaultComparer;
        paths = [];
        foreach (var path in store.GetStringList(Key))
        {
            if (!string.IsNullOrWhiteSpace(path) && !paths.Contains(path, this.comparer) && paths.Count < Capacity)
            {
                paths.Add(path);
            }
        }
    }

    /// <summary>Raised after the list changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the running system's path comparison: ignoring case on Windows and macOS.</summary>
    public static StringComparer DefaultComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Gets the paths, most recent first.</summary>
    public IReadOnlyList<string> Paths => paths;

    /// <summary>Puts a file at the top of the list.</summary>
    public void Add(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        paths.RemoveAll(p => comparer.Equals(p, path));
        paths.Insert(0, path);
        if (paths.Count > Capacity)
        {
            paths.RemoveRange(Capacity, paths.Count - Capacity);
        }

        Persist();
    }

    /// <summary>Takes a file off the list.</summary>
    public void Remove(string path)
    {
        if (paths.RemoveAll(p => comparer.Equals(p, path)) > 0)
        {
            Persist();
        }
    }

    /// <summary>Empties the list.</summary>
    public void Clear()
    {
        if (paths.Count > 0)
        {
            paths.Clear();
            Persist();
        }
    }

    /// <summary>Gets the files to show, dropping (from the list too) those that no longer exist.</summary>
    /// <param name="exists">Whether a file exists: <c>File.Exists</c> on the desktop.</param>
    public IReadOnlyList<RecentFile> Visible(Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);
        if (paths.RemoveAll(p => !exists(p)) > 0)
        {
            Persist();
        }

        return paths.ConvertAll(p => new RecentFile(p));
    }

    private void Persist()
    {
        store.SetStringList(Key, paths);
        store.Flush();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

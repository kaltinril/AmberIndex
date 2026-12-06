namespace AmberIndex.Editor.Shell;

using System;

/// <summary>The file a recent files list asks to open.</summary>
/// <param name="path">The file's path.</param>
public sealed class RecentFileEventArgs(string path) : EventArgs
{
    /// <summary>Gets the file's path.</summary>
    public string Path { get; } = path;
}

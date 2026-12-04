namespace AmberIndex.Editor.Shell;

using System.IO;

/// <summary>A file in the recent files list: its path, its name and its folder.</summary>
/// <param name="Path">The file's full path.</param>
public sealed record RecentFile(string Path)
{
    /// <summary>Gets the file's name.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Gets the file's folder, or an empty string.</summary>
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
}

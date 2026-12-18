using System;
using System.IO;

namespace AmberIndex.Editor.Core;

/// <summary>
/// A file on disk as <see cref="OpenedFile.File"/> identifies it: its full path, and for comparing, the file that path leads
/// to with each symbolic link or junction on the way followed, compared as the system's file names usually are (ignoring
/// case on Windows and macOS). A link to a file, or to a folder it is in, is the same file as its target; a hard link is
/// not seen.
/// </summary>
internal sealed class FilePath : IEquatable<FilePath>
{
    private static readonly StringComparer Comparer =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // Resolved once, when the file is chosen: a link changed later is not followed again.
    private readonly string target;

    public FilePath(string path)
    {
        Full = Path.GetFullPath(path);
        target = Resolve(Full);
    }

    /// <summary>Gets the full path, as chosen: saving writes through it, so a link stays a link.</summary>
    public string Full { get; }

    public bool Equals(FilePath? other) => other is not null && Comparer.Equals(target, other.target);

    public override bool Equals(object? obj) => Equals(obj as FilePath);

    public override int GetHashCode() => Comparer.GetHashCode(target);

    public override string ToString() => Full;

    // Links followed before a path is left as reached: a loop of links stops here instead of walking forever.
    private const int MaxLinks = 40;

    // Walks the path from its root, replacing each folder, and then the file, that is a link by its final target, whose
    // own folders are walked in turn (a target may be written through another link, as macOS's /var leads to
    // /private/var). A part that cannot be read stays as written.
    private static string Resolve(string full)
    {
        var links = 0;
        return Resolve(full, ref links);
    }

    private static string Resolve(string full, ref int links)
    {
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            return full;
        }

        var resolved = root;
        foreach (var part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Combine(resolved, part);
            if (links < MaxLinks && FinalTarget(next) is { } target)
            {
                links++;
                next = Resolve(target, ref links);
            }

            resolved = next;
        }

        return resolved;
    }

    private static string? FinalTarget(string path)
    {
        try
        {
            FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return info.LinkTarget is null ? null : info.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

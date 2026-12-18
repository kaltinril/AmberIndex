using System;
using System.IO;

namespace AmberIndex.Editor.Core;

/// <summary>
/// A file on disk as <see cref="OpenedFile.File"/> identifies it: its full path, compared as the system's file names
/// usually are (ignoring case on Windows and macOS).
/// </summary>
internal sealed class FilePath(string path) : IEquatable<FilePath>
{
    private static readonly StringComparer Comparer =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Gets the full path.</summary>
    public string Full { get; } = Path.GetFullPath(path);

    public bool Equals(FilePath? other) => other is not null && Comparer.Equals(Full, other.Full);

    public override bool Equals(object? obj) => Equals(obj as FilePath);

    public override int GetHashCode() => Comparer.GetHashCode(Full);

    public override string ToString() => Full;
}

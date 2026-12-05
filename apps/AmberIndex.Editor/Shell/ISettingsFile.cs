namespace AmberIndex.Editor.Shell;

/// <summary>
/// The file behind a <see cref="JsonSettingsStore"/>: the desktop head's file in the user's application data folder, or
/// memory in tests. Either method may throw an <see cref="System.IO.IOException"/> or an
/// <see cref="System.UnauthorizedAccessException"/>; the store treats both as no file.
/// </summary>
public interface ISettingsFile
{
    /// <summary>Reads the whole file, or returns <see langword="null"/> when there is none.</summary>
    string? Read();

    /// <summary>Replaces the file's content; an implementation writes atomically, so a failed write leaves the old file.</summary>
    void Write(string content);
}

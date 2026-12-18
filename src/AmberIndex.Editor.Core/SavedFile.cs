using System;

namespace AmberIndex.Editor.Core;

/// <summary>The file a save as wrote (<see cref="IFileAccess.SaveAsAsync"/>): its name, and what identifies it for later saves.</summary>
public sealed class SavedFile
{
    /// <summary>Creates a saved file.</summary>
    /// <param name="name">The name to show the user.</param>
    /// <param name="file">As for <see cref="OpenedFile.File"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public SavedFile(string name, object? file = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        File = file;
    }

    /// <summary>Gets the name to show the user.</summary>
    public string Name { get; }

    /// <summary>Gets what identifies the file to the head, as <see cref="OpenedFile.File"/> does.</summary>
    public object? File { get; }
}

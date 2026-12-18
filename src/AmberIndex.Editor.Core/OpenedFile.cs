using System;

namespace AmberIndex.Editor.Core;

/// <summary>A token file the user picked: its name, its exact bytes, and what identifies it for later saves.</summary>
public sealed class OpenedFile
{
    /// <summary>Creates an opened file.</summary>
    /// <param name="name">The name to show the user, such as <c>game.tokens.json</c>.</param>
    /// <param name="content">The file's bytes, exactly as stored.</param>
    /// <param name="file">What identifies the file to the head (<see cref="File"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public OpenedFile(string name, ReadOnlyMemory<byte> content, object? file = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Content = content;
        File = file;
    }

    /// <summary>Gets the name to show the user.</summary>
    public string Name { get; }

    /// <summary>Gets the file's bytes, exactly as stored.</summary>
    public ReadOnlyMemory<byte> Content { get; }

    /// <summary>
    /// Gets what identifies the file to the head that opened it (a path, a browser's file handle), which the editor hands
    /// back to <see cref="IFileAccess.SaveAsync"/> and otherwise only compares: two that are equal (<see cref="object.Equals(object)"/>)
    /// are the same file. Null for a file the head can neither write back nor recognize.
    /// </summary>
    public object? File { get; }
}

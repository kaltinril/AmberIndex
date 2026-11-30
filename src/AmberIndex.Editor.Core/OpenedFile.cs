using System;

namespace AmberIndex.Editor.Core;

/// <summary>A token file the user picked: its name and its exact bytes.</summary>
public sealed class OpenedFile
{
    /// <summary>Creates an opened file.</summary>
    /// <param name="name">The name to show the user, such as <c>game.tokens.json</c>.</param>
    /// <param name="content">The file's bytes, exactly as stored.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public OpenedFile(string name, ReadOnlyMemory<byte> content)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Content = content;
    }

    /// <summary>Gets the name to show the user.</summary>
    public string Name { get; }

    /// <summary>Gets the file's bytes, exactly as stored.</summary>
    public ReadOnlyMemory<byte> Content { get; }
}

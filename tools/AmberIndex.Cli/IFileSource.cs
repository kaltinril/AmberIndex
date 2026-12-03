using System;
using System.Collections.Generic;
using System.IO;

namespace AmberIndex.Cli;

/// <summary>Where the tool reads and writes token files: the disk, or memory in tests.</summary>
internal interface IFileSource
{
    /// <summary>Opens a token file for reading.</summary>
    /// <param name="path">The path as the command line gives it.</param>
    /// <returns>A readable stream the caller disposes.</returns>
    /// <exception cref="IOException">The file cannot be read (missing, locked, a directory).</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be read.</exception>
    Stream OpenRead(string path);

    /// <summary>Replaces the bytes of an existing token file, leaving it either unchanged or holding exactly <paramref name="content"/>.</summary>
    /// <param name="path">The path as the command line gives it; the file must exist.</param>
    /// <param name="content">The bytes the file holds afterwards.</param>
    /// <exception cref="IOException">The file is missing or cannot be written; the message says what is left.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be written; it is unchanged.</exception>
    void Write(string path, ReadOnlySpan<byte> content);

    /// <summary>Returns whether a file exists at the path.</summary>
    bool Exists(string path);

    /// <summary>Returns the names of the files directly in a folder; none when the folder does not exist.</summary>
    /// <param name="folder">The folder as the command line gives it, ending with its separator, or empty for the current folder.</param>
    /// <exception cref="IOException">The folder cannot be listed.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder may not be listed.</exception>
    IEnumerable<string> GetFileNames(string folder);
}

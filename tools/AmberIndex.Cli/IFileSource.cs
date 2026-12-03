using System.IO;

namespace AmberIndex.Cli;

/// <summary>Where the tool reads token files from: the disk, or memory in tests.</summary>
internal interface IFileSource
{
    /// <summary>Opens a token file for reading.</summary>
    /// <param name="path">The path as the command line gives it.</param>
    /// <returns>A readable stream the caller disposes.</returns>
    /// <exception cref="IOException">The file cannot be read (missing, locked, a directory).</exception>
    /// <exception cref="System.UnauthorizedAccessException">The file may not be read.</exception>
    Stream OpenRead(string path);
}

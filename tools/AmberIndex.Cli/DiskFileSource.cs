using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AmberIndex.Editor.Core;

namespace AmberIndex.Cli;

/// <summary>Reads and writes token files on the disk; a relative path resolves against the current directory.</summary>
internal sealed class DiskFileSource : IFileSource
{
    public Stream OpenRead(string path) => File.OpenRead(path);

    // The editor's in-place save: the file keeps its attributes, permissions and links, and a failed write leaves a backup.
    public void Write(string path, ReadOnlySpan<byte> content) => InPlaceFileWriter.Write(path, content);

    public bool Exists(string path) => File.Exists(path);

    public IEnumerable<string> GetFileNames(string folder)
    {
        var directory = folder.Length == 0 ? "." : folder;
        return Directory.Exists(directory) ? Directory.EnumerateFiles(directory).Select(file => Path.GetFileName(file)).ToList() : [];
    }
}

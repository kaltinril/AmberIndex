using System.IO;

namespace AmberIndex.Cli;

/// <summary>Reads token files from the disk; a relative path resolves against the current directory.</summary>
internal sealed class DiskFileSource : IFileSource
{
    public Stream OpenRead(string path) => File.OpenRead(path);
}

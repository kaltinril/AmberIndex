using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AmberIndex.Cli.Tests.Support;

/// <summary>Token files held in memory, so the tests never touch the disk; an unknown path cannot be read.</summary>
internal sealed class InMemoryFiles : IFileSource
{
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);

    public InMemoryFiles Add(string path, string json)
    {
        files[path] = Encoding.UTF8.GetBytes(json);
        return this;
    }

    public Stream OpenRead(string path) =>
        files.TryGetValue(path, out var bytes) ? new MemoryStream(bytes, writable: false) : throw new FileNotFoundException("Could not find file '" + path + "'.", path);
}

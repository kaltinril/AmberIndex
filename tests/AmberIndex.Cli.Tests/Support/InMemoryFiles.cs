using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AmberIndex.Cli.Tests.Support;

/// <summary>
/// Token files held in memory, so the tests never touch the disk; an unknown path cannot be read. A path's folder is the
/// text up to its last <c>/</c>.
/// </summary>
internal sealed class InMemoryFiles : IFileSource
{
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Count, bool Partway)> failingWrites = new(StringComparer.Ordinal);

    /// <summary>Gets every write, in order, the failed ones included.</summary>
    public List<string> Writes { get; } = [];

    public InMemoryFiles Add(string path, string json)
    {
        files[path] = Encoding.UTF8.GetBytes(json);
        return this;
    }

    /// <summary>
    /// Makes the next <paramref name="count"/> writes to <paramref name="path"/> fail with an <see cref="IOException"/>,
    /// leaving it unchanged, or with <paramref name="partway"/> holding the first half of the new bytes, as a full disk does.
    /// </summary>
    public InMemoryFiles FailWritesTo(string path, int count = int.MaxValue, bool partway = false)
    {
        failingWrites[path] = (count, partway);
        return this;
    }

    public byte[] Bytes(string path) => files[path];

    /// <summary>Every file's bytes as hex, so a test compares all of them, byte for byte, before and after a run.</summary>
    public Dictionary<string, string> Snapshot() => files.ToDictionary(entry => entry.Key, entry => Convert.ToHexString(entry.Value), StringComparer.Ordinal);

    public Stream OpenRead(string path) =>
        files.TryGetValue(path, out var bytes) ? new MemoryStream(bytes, writable: false) : throw new FileNotFoundException("Could not find file '" + path + "'.", path);

    public void Write(string path, ReadOnlySpan<byte> content)
    {
        Writes.Add(path);
        if (!files.ContainsKey(path))
        {
            throw new FileNotFoundException("Could not find file '" + path + "'.", path);
        }

        if (failingWrites.TryGetValue(path, out var failing) && failing.Count > 0)
        {
            failingWrites[path] = (failing.Count - 1, failing.Partway);
            if (failing.Partway)
            {
                files[path] = content[..(content.Length / 2)].ToArray();
            }

            throw new IOException("The disk is full.");
        }

        files[path] = content.ToArray();
    }

    public bool Exists(string path) => files.ContainsKey(path);

    public IEnumerable<string> GetFileNames(string folder) =>
        files.Keys.Where(path => path.StartsWith(folder, StringComparison.Ordinal) && path.IndexOf('/', folder.Length) < 0).Select(path => path[folder.Length..]);
}

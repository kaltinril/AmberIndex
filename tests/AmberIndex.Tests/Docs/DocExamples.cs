using System;
using System.IO;

namespace AmberIndex.Tests.Docs;

/// <summary>Reads the docs site's example token files (docs/articles/examples/), embedded into the test assembly.</summary>
internal static class DocExamples
{
    public static Stream OpenRead(string name) =>
        typeof(DocExamples).Assembly.GetManifestResourceStream("DocExamples/" + name)
        ?? throw new ArgumentException($"No docs example named '{name}' in docs/articles/examples/.", nameof(name));

    public static byte[] ReadBytes(string name)
    {
        using var stream = OpenRead(name);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}

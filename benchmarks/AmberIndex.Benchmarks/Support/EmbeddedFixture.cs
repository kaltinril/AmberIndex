using System;
using System.IO;

namespace AmberIndex.Benchmarks.Support;

/// <summary>Reads the fixtures this project embeds from the test corpus (see the csproj), byte for byte.</summary>
internal static class EmbeddedFixture
{
    public const string Primer = "Fixtures/github-primer.tokens.json";

    public static byte[] ReadBytes(string logicalName)
    {
        using var stream = typeof(EmbeddedFixture).Assembly.GetManifestResourceStream(logicalName)
            ?? throw new ArgumentException($"No embedded fixture named '{logicalName}'; check the csproj.", nameof(logicalName));
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}

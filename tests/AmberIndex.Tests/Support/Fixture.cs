using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace AmberIndex.Tests.Support;

/// <summary>
/// Reads the byte-exact fixtures under <c>tests/AmberIndex.Tests/Fixtures/</c>. The test project embeds
/// every file in that folder (except its README) with the logical name <c>Fixtures/&lt;relative path&gt;</c>,
/// so tests get the committed bytes without touching the disk.
/// </summary>
internal static class Fixture
{
    private const string ResourcePrefix = "Fixtures/";

    private static readonly Assembly TestAssembly = typeof(Fixture).Assembly;

    /// <summary>
    /// Gets the name of every embedded fixture: its path relative to <c>Fixtures/</c>, with <c>/</c>
    /// separators, sorted ordinally.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = LoadNames();

    /// <summary>Returns the exact bytes of a fixture, including any BOM and the file's own line endings.</summary>
    /// <param name="name">The fixture's path relative to <c>Fixtures/</c>, with <c>/</c> separators.</param>
    /// <exception cref="ArgumentException">No fixture with that name is embedded.</exception>
    public static byte[] ReadBytes(string name)
    {
        using var stream = OpenRead(name);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Opens a read-only stream over the exact bytes of a fixture. The caller disposes it.</summary>
    /// <param name="name">The fixture's path relative to <c>Fixtures/</c>, with <c>/</c> separators.</param>
    /// <exception cref="ArgumentException">No fixture with that name is embedded.</exception>
    public static Stream OpenRead(string name)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        return TestAssembly.GetManifestResourceStream(ResourcePrefix + name)
            ?? throw new ArgumentException(
                $"No embedded fixture named '{name}'. Embedded fixtures: [{string.Join(", ", Names)}]. "
                + "Every file under tests/AmberIndex.Tests/Fixtures/ except README.md is embedded; check the name and folder.",
                nameof(name));
    }

    private static string[] LoadNames()
    {
        var names = new List<string>();
        foreach (var resource in TestAssembly.GetManifestResourceNames())
        {
            if (resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                names.Add(resource.Substring(ResourcePrefix.Length));
            }
        }

        var sorted = names.ToArray();
        Array.Sort(sorted, StringComparer.Ordinal);
        return sorted;
    }
}

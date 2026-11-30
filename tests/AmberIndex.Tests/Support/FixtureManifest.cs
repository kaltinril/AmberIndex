using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AmberIndex.Tests.Support;

/// <summary>The way an embedded fixture disagrees with <c>Fixtures/fixtures.sha256</c>.</summary>
internal enum FixtureDriftKind
{
    /// <summary>The fixture's bytes no longer have the recorded SHA-256.</summary>
    Changed,

    /// <summary>The manifest lists a fixture that is not embedded.</summary>
    Missing,

    /// <summary>A non-vendored fixture is embedded but not listed.</summary>
    Unlisted,

    /// <summary>The manifest lists a vendored fixture, whose single source of truth is <see cref="VendoredFixtures"/>.</summary>
    VendoredListed,
}

/// <summary>One fixture that disagrees with the manifest, with a message that names it and says how to fix it.</summary>
internal sealed class FixtureDrift(FixtureDriftKind kind, string name, string message)
{
    public FixtureDriftKind Kind { get; } = kind;

    /// <summary>The fixture's path relative to <c>Fixtures/</c>, with <c>/</c> separators.</summary>
    public string Name { get; } = name;

    /// <summary>A message starting with <c>"&lt;name&gt;: "</c>.</summary>
    public string Message { get; } = message;

    public override string ToString() => Message;
}

/// <summary>
/// Reads and checks <c>tests/AmberIndex.Tests/Fixtures/fixtures.sha256</c>, the SHA-256 of every non-vendored fixture in
/// <c>sha256sum</c> format (<c>&lt;64 lowercase hex&gt;  &lt;path relative to Fixtures/&gt;</c>, one per line). The file is
/// embedded under its own logical name, outside the <c>Fixtures/</c> prefix, so it is never enumerated as a fixture.
/// Only <c>eng/Update-FixtureManifest.ps1</c> writes it; tests only compare.
/// </summary>
internal static class FixtureManifest
{
    /// <summary>The manifest's logical resource name; the test csproj embeds it under exactly this name.</summary>
    public const string ResourceName = "fixtures.sha256";

    /// <summary>Adds new fixtures to the manifest; run from the repository root.</summary>
    public const string UpdateCommand = "pwsh eng/Update-FixtureManifest.ps1";

    /// <summary>Also records changed and removed fixtures; only for a deliberate change to an existing fixture.</summary>
    public const string AcceptChangesCommand = UpdateCommand + " -AcceptChanges";

    private const string ManifestPath = "tests/AmberIndex.Tests/Fixtures/fixtures.sha256";
    private const string FixturesPath = "tests/AmberIndex.Tests/Fixtures/";
    private const int HashLength = 64;
    private const string Separator = "  ";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads and parses the embedded manifest.</summary>
    public static IReadOnlyDictionary<string, string> ReadEmbedded()
    {
        using var stream = typeof(FixtureManifest).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"The fixture manifest is not embedded as '{ResourceName}'. Create {ManifestPath} with '{UpdateCommand}' "
                + "and keep its EmbeddedResource item in AmberIndex.Tests.csproj.");
        using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: false);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Parses manifest text into a map from fixture name to lowercase hex SHA-256.</summary>
    /// <exception cref="FormatException">A line is malformed or a path is listed twice; the message names the line.</exception>
    public static IReadOnlyDictionary<string, string> Parse(string text)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            var lineNumber = (i + 1).ToString(CultureInfo.InvariantCulture);
            if (line.Length <= HashLength + Separator.Length
                || !IsLowercaseHex(line, HashLength)
                || string.CompareOrdinal(line, HashLength, Separator, 0, Separator.Length) != 0)
            {
                throw new FormatException(
                    $"{ManifestPath} line {lineNumber} is not '<64 lowercase hex digits>  <path>': '{line}'. "
                    + $"Regenerate the file with '{UpdateCommand}' instead of editing it by hand.");
            }

            var name = line.Substring(HashLength + Separator.Length);
            if (name.IndexOf('\\') >= 0 || name[0] == '/' || name[0] == ' ')
            {
                throw new FormatException(
                    $"{ManifestPath} line {lineNumber} has path '{name}'; paths are relative to Fixtures/ with '/' separators.");
            }

            if (entries.ContainsKey(name))
            {
                throw new FormatException($"{ManifestPath} line {lineNumber} lists '{name}' a second time.");
            }

            entries.Add(name, line.Substring(0, HashLength));
        }

        return entries;
    }

    /// <summary>Returns the lowercase hex SHA-256 of <paramref name="bytes"/>, as <c>sha256sum</c> prints it.</summary>
    public static string Sha256Hex(byte[] bytes)
    {
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(bytes);
        var hex = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
        {
            hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }

        return hex.ToString();
    }

    /// <summary>
    /// Compares the embedded fixtures with the manifest and returns every disagreement, ordered by fixture name
    /// (ordinal). Vendored fixtures must be absent from the manifest: their bytes are checked against upstream blob ids.
    /// </summary>
    /// <param name="manifest">The parsed manifest.</param>
    /// <param name="fixtures">Every embedded fixture's name and bytes.</param>
    /// <param name="isVendored">Whether a fixture name lies in a vendored set's folder.</param>
    public static IReadOnlyList<FixtureDrift> FindDrift(
        IReadOnlyDictionary<string, string> manifest,
        IReadOnlyDictionary<string, byte[]> fixtures,
        Func<string, bool> isVendored)
    {
        var drift = new List<FixtureDrift>();

        foreach (var entry in manifest)
        {
            var name = entry.Key;
            if (isVendored(name))
            {
                drift.Add(new FixtureDrift(
                    FixtureDriftKind.VendoredListed,
                    name,
                    $"{name}: is vendored, so its bytes are checked against the upstream git blob id in Support/VendoredFixtures.cs; "
                    + $"it must not also be listed in {ManifestPath}. Run '{AcceptChangesCommand}' to drop the entry, and add the "
                    + "folder to VendoredFixtures.Folders and the script's vendored list if the set is new."));
            }
            else if (!fixtures.TryGetValue(name, out var bytes))
            {
                drift.Add(new FixtureDrift(
                    FixtureDriftKind.Missing,
                    name,
                    $"{name}: is listed in {ManifestPath} but is not embedded. Restore it with 'git checkout -- {FixturesPath}{name}'; "
                    + $"if it was removed deliberately, run '{AcceptChangesCommand}'."));
            }
            else
            {
                var actual = Sha256Hex(bytes);
                if (!string.Equals(actual, entry.Value, StringComparison.Ordinal))
                {
                    drift.Add(new FixtureDrift(
                        FixtureDriftKind.Changed,
                        name,
                        $"{name}: bytes changed on disk (recorded SHA-256 {entry.Value}, embedded {actual}; the embedded file is "
                        + $"{Describe(bytes)}). An editor or formatter may have converted its line endings, BOM or indentation. "
                        + $"Restore it with 'git checkout -- {FixturesPath}{name}'; if the change is deliberate, run '{AcceptChangesCommand}'."));
                }
            }
        }

        foreach (var name in fixtures.Keys)
        {
            if (!isVendored(name) && !manifest.ContainsKey(name))
            {
                drift.Add(new FixtureDrift(
                    FixtureDriftKind.Unlisted,
                    name,
                    $"{name}: is a fixture with no SHA-256 in {ManifestPath}. Record it by running '{UpdateCommand}' from the "
                    + "repository root, then commit the manifest with the fixture."));
            }
        }

        drift.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        return drift;
    }

    /// <summary>Describes the length, BOM and line endings of <paramref name="bytes"/> for a failure message.</summary>
    private static string Describe(byte[] bytes)
    {
        int crlf = 0, lf = 0, cr = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\r')
            {
                if (i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')
                {
                    crlf++;
                    i++;
                }
                else
                {
                    cr++;
                }
            }
            else if (bytes[i] == (byte)'\n')
            {
                lf++;
            }
        }

        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0} bytes, {1}, {2} CRLF, {3} LF-only and {4} CR-only line endings",
            bytes.Length,
            bom ? "with a UTF-8 BOM" : "no BOM",
            crlf,
            lf,
            cr);
    }

    private static bool IsLowercaseHex(string text, int length)
    {
        for (var i = 0; i < length; i++)
        {
            var c = text[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// Proves the vendored third-party fixtures (the DTCG test suite and the Terrazzo real-world files) reach the tests
/// as the exact bytes upstream committed: any line-ending conversion, BOM, re-format or truncation anywhere between
/// upstream and the embedded resource changes the git blob id and fails here, on every test target. These are
/// pipeline checks only; reading the files as tokens is the reader's and the conformance tests' job.
/// </summary>
public sealed class VendoredFixtureTests
{
    private const string DtcgFormatFolder = VendoredFixtures.DtcgTestSuiteFolder + "tests/2025.10/format/";
    private const string DtcgFormatManifest = DtcgFormatFolder + "manifest.json";

    private static readonly Dictionary<string, VendoredFile> ByName =
        VendoredFixtures.All.ToDictionary(file => file.Name, StringComparer.Ordinal);

    private static readonly JsonDocumentOptions LenientJson = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static TheoryData<string> AllVendoredNames { get; } = new(VendoredFixtures.All.Select(file => file.Name));

    [Theory]
    [MemberData(nameof(AllVendoredNames))]
    public void Embedded_vendored_file_has_the_upstream_length_and_git_blob_id(string name)
    {
        var recorded = ByName[name];

        var bytes = Fixture.ReadBytes(name);

        (bytes.Length, GitBlobId(bytes)).ShouldBe((recorded.Length, recorded.BlobId));
    }

    [Fact]
    public void Dtcg_test_suite_folder_embeds_exactly_the_recorded_files()
    {
        var embedded = Fixture.Names.Where(name => name.StartsWith(VendoredFixtures.DtcgTestSuiteFolder, StringComparison.Ordinal));

        embedded.ShouldBe(VendoredFixtures.DtcgTestSuite.Select(file => file.Name), ignoreOrder: true);
    }

    [Fact]
    public void Terrazzo_folder_embeds_exactly_the_recorded_files()
    {
        var embedded = Fixture.Names.Where(name => name.StartsWith(VendoredFixtures.TerrazzoFolder, StringComparison.Ordinal));

        embedded.ShouldBe(VendoredFixtures.Terrazzo.Select(file => file.Name), ignoreOrder: true);
    }

    [Theory]
    [MemberData(nameof(AllVendoredNames))]
    public void Vendored_file_is_well_formed_json_with_comments_and_trailing_commas_allowed(string name)
    {
        // A UTF-8 BOM is legal in a token file but JsonDocument.Parse(bytes) rejects it; whether a BOM belongs in
        // the file at all is the blob-id test's question, not this one's.
        var bytes = Fixture.ReadBytes(name);
        var json = new ReadOnlyMemory<byte>(bytes, Utf8BomLength(bytes), bytes.Length - Utf8BomLength(bytes));

        Should.NotThrow(() => JsonDocument.Parse(json, LenientJson).Dispose());
    }

    [Fact]
    public void Dtcg_format_manifest_inputs_are_exactly_the_vendored_fixture_files()
    {
        var expected = VendoredFixtures.DtcgTestSuite
            .Select(file => file.Name)
            .Where(name => !string.Equals(name, DtcgFormatManifest, StringComparison.Ordinal));

        var inputs = ReadDtcgFormatManifest().Select(test => DtcgFormatFolder + test.Input);

        inputs.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public void Dtcg_format_manifest_lists_93_positive_and_127_negative_tests()
    {
        var counts = ReadDtcgFormatManifest()
            .GroupBy(test => test.Type, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        counts.ShouldBe(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["PositiveEvaluationTest"] = 93,
                ["NegativeEvaluationTest"] = 127,
            },
            ignoreOrder: true);
    }

    private static List<(string Type, string Input)> ReadDtcgFormatManifest()
    {
        using var document = JsonDocument.Parse(Fixture.ReadBytes(DtcgFormatManifest));
        var tests = new List<(string Type, string Input)>();
        foreach (var test in document.RootElement.GetProperty("tests").EnumerateArray())
        {
            tests.Add((test.GetProperty("type").GetString()!, test.GetProperty("input").GetString()!));
        }

        return tests;
    }

    private static int Utf8BomLength(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;

    /// <summary>Computes git's blob id: lowercase hex SHA-1 of <c>"blob &lt;length&gt;\0"</c> followed by the bytes.</summary>
    private static string GitBlobId(byte[] bytes)
    {
        var header = Encoding.ASCII.GetBytes("blob " + bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\0");
        var buffer = new byte[header.Length + bytes.Length];
        Buffer.BlockCopy(header, 0, buffer, 0, header.Length);
        Buffer.BlockCopy(bytes, 0, buffer, header.Length, bytes.Length);

#pragma warning disable CA5350 // Git object ids are SHA-1 by definition; this identifies content, it is not a security use.
        using var sha1 = SHA1.Create();
#pragma warning restore CA5350
        var hash = sha1.ComputeHash(buffer);

        var hex = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
        {
            hex.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return hex.ToString();
    }
}

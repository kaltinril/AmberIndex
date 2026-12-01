using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// The corpus-drift guard: every embedded fixture must have the SHA-256 recorded in <c>Fixtures/fixtures.sha256</c>,
/// so an editor that converts line endings, adds or strips a BOM or re-formats a fixture fails here, naming the
/// fixture, before a round-trip test can compare against bytes nobody committed. Vendored fixtures are checked against
/// their upstream git blob ids by <see cref="VendoredFixtureTests"/> instead and are deliberately absent from the
/// manifest. The guard only compares; it never writes a fixture or the manifest. The in-memory cases prove the guard
/// can fail, once for each kind of drift it reports.
/// </summary>
public sealed class CorpusDriftTests
{
    private const string LfName = "group/lf.tokens.json";
    private const string OtherName = "other.tokens.json";
    private const string VendoredName = "vendored-set/upstream.json";

    private static readonly byte[] LfBytes = Bytes.Utf8("{\n  \"a\": { \"$type\": \"number\", \"$value\": 1 }\n}\n");
    private static readonly byte[] OtherBytes = Bytes.Utf8("{}");

    [Fact]
    public void Every_embedded_fixture_matches_its_recorded_sha256()
    {
        var manifest = FixtureManifest.ReadEmbedded();

        var drift = FixtureManifest.FindDrift(manifest, ReadAllFixtures(), VendoredFixtures.IsVendored);

        drift.Select(d => d.Message).ToArray().ShouldBeEmpty();
    }

    [Fact]
    public void FindDrift_lf_fixture_converted_to_crlf_reports_it_changed_with_its_new_line_endings()
    {
        var manifest = Manifest((LfName, LfBytes), (OtherName, OtherBytes));

        var drift = FindDrift(manifest, (LfName, LfToCrlf(LfBytes)), (OtherName, OtherBytes));

        Summaries(drift).ShouldBe([(FixtureDriftKind.Changed, LfName)]);
        drift[0].Message.ShouldStartWith(LfName + ": ", Case.Sensitive);
        drift[0].Message.ShouldContain("3 CRLF", Case.Sensitive);
        drift[0].Message.ShouldContain(FixtureManifest.AcceptChangesCommand, Case.Sensitive);
    }

    [Fact]
    public void FindDrift_listed_fixture_not_embedded_reports_it_missing()
    {
        var manifest = Manifest((LfName, LfBytes), (OtherName, OtherBytes));

        var drift = FindDrift(manifest, (OtherName, OtherBytes));

        Summaries(drift).ShouldBe([(FixtureDriftKind.Missing, LfName)]);
    }

    [Fact]
    public void FindDrift_embedded_fixture_not_listed_reports_it_unlisted_with_the_update_command()
    {
        var manifest = Manifest((OtherName, OtherBytes));

        var drift = FindDrift(manifest, (LfName, LfBytes), (OtherName, OtherBytes));

        Summaries(drift).ShouldBe([(FixtureDriftKind.Unlisted, LfName)]);
        drift[0].Message.ShouldContain(FixtureManifest.UpdateCommand, Case.Sensitive);
    }

    [Fact]
    public void FindDrift_vendored_fixture_listed_in_the_manifest_reports_it_as_a_second_source_of_truth()
    {
        var manifest = Manifest((VendoredName, LfBytes), (OtherName, OtherBytes));

        var drift = FindDrift(manifest, (VendoredName, LfBytes), (OtherName, OtherBytes));

        Summaries(drift).ShouldBe([(FixtureDriftKind.VendoredListed, VendoredName)]);
    }

    private static Dictionary<string, byte[]> ReadAllFixtures() =>
        Fixture.Names.ToDictionary(name => name, Fixture.ReadBytes, StringComparer.Ordinal);

    private static Dictionary<string, string> Manifest(params (string Name, byte[] Bytes)[] files) =>
        files.ToDictionary(file => file.Name, file => FixtureManifest.Sha256Hex(file.Bytes), StringComparer.Ordinal);

    private static IReadOnlyList<FixtureDrift> FindDrift(Dictionary<string, string> manifest, params (string Name, byte[] Bytes)[] embedded) =>
        FixtureManifest.FindDrift(
            manifest,
            embedded.ToDictionary(file => file.Name, file => file.Bytes, StringComparer.Ordinal),
            name => name.StartsWith("vendored-set/", StringComparison.Ordinal));

    private static (FixtureDriftKind Kind, string Name)[] Summaries(IReadOnlyList<FixtureDrift> drift) =>
        drift.Select(d => (d.Kind, d.Name)).ToArray();

    private static byte[] LfToCrlf(byte[] bytes)
    {
        var result = new List<byte>(bytes.Length + 8);
        foreach (var b in bytes)
        {
            if (b == (byte)'\n')
            {
                result.Add((byte)'\r');
            }

            result.Add(b);
        }

        return result.ToArray();
    }
}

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
/// manifest. The guard only compares; it never writes a fixture or the manifest.
/// </summary>
public sealed class CorpusDriftTests
{
    private const string LfFixture = "number-lf-2space.tokens.json";
    private const string CrlfBomFixture = "number-crlf-4space-bom-no-final-newline.tokens.json";

    [Fact]
    public void Every_embedded_fixture_matches_its_recorded_sha256()
    {
        var manifest = FixtureManifest.ReadEmbedded();

        var drift = FixtureManifest.FindDrift(manifest, ReadAllFixtures(), VendoredFixtures.IsVendored);

        drift.Select(d => d.Message).ToArray().ShouldBeEmpty();
    }

    [Fact]
    public void FindDrift_copy_of_the_crlf_fixture_converted_to_lf_names_that_fixture()
    {
        var fixtures = ReadAllFixtures();
        fixtures[CrlfBomFixture] = CrlfToLf(fixtures[CrlfBomFixture]);

        var drift = FixtureManifest.FindDrift(FixtureManifest.ReadEmbedded(), fixtures, VendoredFixtures.IsVendored);

        drift.Select(d => (d.Kind, d.Name)).ToArray().ShouldBe([(FixtureDriftKind.Changed, CrlfBomFixture)]);
    }

    [Fact]
    public void FindDrift_copy_of_the_lf_fixture_converted_to_crlf_names_that_fixture()
    {
        var fixtures = ReadAllFixtures();
        fixtures[LfFixture] = LfToCrlf(fixtures[LfFixture]);

        var drift = FixtureManifest.FindDrift(FixtureManifest.ReadEmbedded(), fixtures, VendoredFixtures.IsVendored);

        drift.Select(d => (d.Kind, d.Name)).ToArray().ShouldBe([(FixtureDriftKind.Changed, LfFixture)]);
    }

    [Fact]
    public void FindDrift_copy_of_the_crlf_fixture_with_its_bom_stripped_names_that_fixture()
    {
        var fixtures = ReadAllFixtures();
        fixtures[CrlfBomFixture] = fixtures[CrlfBomFixture].Skip(3).ToArray();

        var drift = FixtureManifest.FindDrift(FixtureManifest.ReadEmbedded(), fixtures, VendoredFixtures.IsVendored);

        drift.Select(d => (d.Kind, d.Name)).ToArray().ShouldBe([(FixtureDriftKind.Changed, CrlfBomFixture)]);
    }

    private static Dictionary<string, byte[]> ReadAllFixtures() =>
        Fixture.Names.ToDictionary(name => name, Fixture.ReadBytes, StringComparer.Ordinal);

    private static byte[] CrlfToLf(byte[] bytes)
    {
        var result = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\r' && i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')
            {
                continue;
            }

            result.Add(bytes[i]);
        }

        return result.ToArray();
    }

    private static byte[] LfToCrlf(byte[] bytes)
    {
        var result = new List<byte>(bytes.Length + 16);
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

using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// Pins the corpus-drift comparison itself on in-memory bytes, so the guard in <see cref="CorpusDriftTests"/> is known
/// to fail, naming the fixture, for every kind of drift: changed bytes, converted line endings, a deleted fixture, a new
/// fixture nobody listed, and a vendored file listed in the manifest as well as in <see cref="VendoredFixtures"/>.
/// </summary>
public sealed class FixtureManifestTests
{
    private const string LfName = "group/lf.tokens.json";
    private const string OtherName = "other.tokens.json";
    private const string VendoredName = "vendored-set/upstream.json";

    private static readonly byte[] LfBytes = Bytes.Utf8("{\n  \"a\": { \"$type\": \"number\", \"$value\": 1 }\n}\n");
    private static readonly byte[] OtherBytes = Bytes.Utf8("{}");

    [Fact]
    public void Sha256Hex_known_input_returns_lowercase_hex_digest()
    {
        var hex = FixtureManifest.Sha256Hex(Bytes.Utf8("abc"));

        hex.ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
    }

    [Fact]
    public void Parse_sha256sum_lines_returns_path_to_hash_map()
    {
        var text = Line(LfBytes, LfName) + Line(OtherBytes, OtherName);

        var entries = FixtureManifest.Parse(text);

        entries.ShouldBe(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [LfName] = FixtureManifest.Sha256Hex(LfBytes),
                [OtherName] = FixtureManifest.Sha256Hex(OtherBytes),
            },
            ignoreOrder: true);
    }

    [Fact]
    public void Parse_path_with_spaces_and_non_ascii_keeps_the_whole_path()
    {
        const string name = "edits/café menu.tokens.json";

        var entries = FixtureManifest.Parse(Line(OtherBytes, name));

        entries.Keys.ShouldBe([name]);
    }

    [Fact]
    public void Parse_empty_text_returns_no_entries()
    {
        var entries = FixtureManifest.Parse(string.Empty);

        entries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not a manifest line\n")]
    [InlineData("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD  upper.json\n")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a  short.json\n")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad single-space.json\n")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  \n")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  back\\slash.json\n")]
    public void Parse_malformed_line_throws_naming_line_one(string text)
    {
        var exception = Should.Throw<FormatException>(() => FixtureManifest.Parse(text));

        exception.Message.ShouldContain("line 1", Case.Sensitive);
    }

    [Fact]
    public void Parse_duplicate_path_throws_naming_the_path()
    {
        var text = Line(LfBytes, LfName) + Line(OtherBytes, LfName);

        var exception = Should.Throw<FormatException>(() => FixtureManifest.Parse(text));

        exception.Message.ShouldContain(LfName, Case.Sensitive);
    }

    [Fact]
    public void FindDrift_every_fixture_matches_returns_nothing()
    {
        var manifest = Manifest((LfName, LfBytes), (OtherName, OtherBytes));

        var drift = FindDrift(manifest, (LfName, LfBytes), (OtherName, OtherBytes));

        drift.ShouldBeEmpty();
    }

    [Fact]
    public void FindDrift_one_byte_changed_reports_that_fixture_as_changed()
    {
        var manifest = Manifest((LfName, LfBytes), (OtherName, OtherBytes));
        var edited = (byte[])LfBytes.Clone();
        edited[edited.Length - 2] = (byte)'!';

        var drift = FindDrift(manifest, (LfName, edited), (OtherName, OtherBytes));

        Summaries(drift).ShouldBe([(FixtureDriftKind.Changed, LfName)]);
    }

    [Fact]
    public void FindDrift_lf_fixture_converted_to_crlf_reports_it_changed_with_its_new_line_endings()
    {
        var manifest = Manifest((LfName, LfBytes));
        var converted = LfToCrlf(LfBytes);

        var drift = FindDrift(manifest, (LfName, converted));

        drift.Single().Kind.ShouldBe(FixtureDriftKind.Changed);
        drift.Single().Message.ShouldContain(LfName, Case.Sensitive);
        drift.Single().Message.ShouldContain("3 CRLF", Case.Sensitive);
        drift.Single().Message.ShouldContain(FixtureManifest.AcceptChangesCommand, Case.Sensitive);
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
        drift.Single().Message.ShouldContain(FixtureManifest.UpdateCommand, Case.Sensitive);
    }

    [Fact]
    public void FindDrift_unlisted_vendored_fixture_reports_nothing()
    {
        var manifest = Manifest((OtherName, OtherBytes));

        var drift = FindDrift(manifest, (VendoredName, LfBytes), (OtherName, OtherBytes));

        drift.ShouldBeEmpty();
    }

    [Fact]
    public void FindDrift_vendored_fixture_listed_in_the_manifest_reports_it_as_a_second_source_of_truth()
    {
        var manifest = Manifest((VendoredName, LfBytes), (OtherName, OtherBytes));

        var drift = FindDrift(manifest, (VendoredName, LfBytes), (OtherName, OtherBytes));

        Summaries(drift).ShouldBe([(FixtureDriftKind.VendoredListed, VendoredName)]);
    }

    [Fact]
    public void FindDrift_several_problems_reports_each_once_in_ordinal_name_order()
    {
        var manifest = Manifest((OtherName, OtherBytes), ("b-missing.json", OtherBytes));

        var drift = FindDrift(manifest, (OtherName, LfBytes), ("a-new.json", OtherBytes));

        Summaries(drift).ShouldBe(
        [
            (FixtureDriftKind.Unlisted, "a-new.json"),
            (FixtureDriftKind.Missing, "b-missing.json"),
            (FixtureDriftKind.Changed, OtherName),
        ]);
    }

    [Fact]
    public void FindDrift_every_message_starts_with_the_fixture_name()
    {
        var manifest = Manifest((OtherName, OtherBytes), ("b-missing.json", OtherBytes), (VendoredName, OtherBytes));

        var drift = FindDrift(manifest, (OtherName, LfBytes), ("a-new.json", OtherBytes), (VendoredName, OtherBytes));

        drift.Count.ShouldBe(4);
        drift.ShouldAllBe(d => d.Message.StartsWith(d.Name + ": ", StringComparison.Ordinal));
    }

    private static string Line(byte[] bytes, string name) => FixtureManifest.Sha256Hex(bytes) + "  " + name + "\n";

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

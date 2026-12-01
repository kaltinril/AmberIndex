using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AmberIndex.Tests.Errors;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// Proves the fixture pipeline delivers the committed bytes unchanged (no line-ending conversion by git,
/// no BOM added or stripped by the build) on every test target. The round-trip tests compare saved output
/// against these bytes, so a pipeline that altered them would make every round-trip result meaningless.
/// The exact bytes of every fixture are pinned by <see cref="CorpusDriftTests"/> (its SHA-256 manifest) and
/// <see cref="VendoredFixtureTests"/> (upstream blob ids); these tests pin the shapes the names promise, and
/// that every fixture loaded from a stream keeps and saves its exact bytes (the byte-array and string loads
/// are in <see cref="SaveRoundTripTests"/>).
/// </summary>
public sealed class FixturePipelineTests
{
    private const string LfFixture = "number-lf-2space.tokens.json";
    private const string CrlfBomFixture = "number-crlf-4space-bom-no-final-newline.tokens.json";

    private const byte Cr = 0x0D;
    private const byte Lf = 0x0A;

    // The DTCG suite's manifest is a JSON file, not a token file: its five top-level arrays are note members (D-03).
    private const string DtcgManifest = DtcgFormatSuite.Folder + "manifest.json";

    private static readonly HashSet<string> DtcgNegatives =
        new(DtcgFormatSuite.Manifest.Where(test => !test.Positive).Select(test => DtcgFormatSuite.Folder + test.Input), StringComparer.Ordinal);

    [Fact]
    public void Lf_fixture_has_no_cr_no_bom_and_a_final_newline()
    {
        var bytes = Fixture.ReadBytes(LfFixture);

        bytes.ShouldNotContain(Cr);
        StartsWithUtf8Bom(bytes).ShouldBeFalse();
        bytes[bytes.Length - 1].ShouldBe(Lf);
    }

    [Fact]
    public void Crlf_fixture_has_a_bom_crlf_endings_and_no_final_newline()
    {
        var bytes = Fixture.ReadBytes(CrlfBomFixture);

        StartsWithUtf8Bom(bytes).ShouldBeTrue();
        bytes.ShouldContain(Lf);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == Lf)
            {
                i.ShouldBeGreaterThan(0);
                bytes[i - 1].ShouldBe(Cr, $"LF at byte {i} is not preceded by CR");
            }
        }

        bytes[bytes.Length - 1].ShouldNotBe(Lf);
    }

    [Fact]
    public void Fixture_names_are_relative_slash_separated_and_exclude_the_readme_and_the_manifest()
    {
        Fixture.Names.ShouldContain(LfFixture);
        Fixture.Names.ShouldContain(CrlfBomFixture);
        Fixture.Names.ShouldNotContain("README.md");
        Fixture.Names.ShouldNotContain(FixtureManifest.ResourceName);
        Fixture.Names.ShouldAllBe(name => name.IndexOf('\\') < 0);
    }

    public static TheoryData<string> AllFixtures()
    {
        var data = new TheoryData<string>();
        foreach (var name in Fixture.Names)
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_loaded_from_a_stream_has_no_document_error_and_keeps_and_saves_its_exact_bytes(string name)
    {
        var expected = Fixture.ReadBytes(name);

        TokenDocument document;
        using (var stream = Fixture.OpenRead(name))
        {
            document = TokenDocument.Load(stream);
        }

        // Content findings (the DTCG suite's negative fixtures have them) carry a path; only a document that cannot be read
        // has an error without one in lenient mode.
        document.Errors.ShouldNotContain(e => e.Path == null);
        document.Root.ShouldNotBeNull();
        document.Source.ToArray().ShouldBe(expected);
        Saved(document).ShouldBe(expected, "Save");
        TreeErrorKindTests.PathsShouldBeAddressable(document);
        if (name == DtcgManifest)
        {
            document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
                Enumerable.Range(2, 5).Select(line => (TokenErrorKind.InvalidMember, TokenErrorSeverity.Warning, (string?)"", line, 3)));
        }
        else if (!DtcgNegatives.Contains(name))
        {
            document.Errors.ShouldNotContain(e => e.Severity == TokenErrorSeverity.Error);
        }
    }

    // The DTCG suite's negative files that the document tree (F02.2) rejects; the rest wait for later features.
    [Theory]
    [InlineData("group/both-value-and-children.json", TokenErrorKind.ValueAndChildren, TokenErrorSeverity.Error, "invalid-group", 10, 5)]
    [InlineData("metadata/deprecated-number.json", TokenErrorKind.InvalidPropertyValue, TokenErrorSeverity.Error, "invalid-color", 10, 20)]
    [InlineData("metadata/deprecated-object.json", TokenErrorKind.InvalidPropertyValue, TokenErrorSeverity.Error, "invalid-color", 10, 20)]
    [InlineData("metadata/description-not-string.json", TokenErrorKind.InvalidPropertyValue, TokenErrorSeverity.Error, "invalid-color", 5, 21)]
    [InlineData("metadata/extensions-not-object.json", TokenErrorKind.InvalidPropertyValue, TokenErrorSeverity.Error, "invalid-color", 10, 20)]
    [InlineData("metadata/unsupported-dollar-property.json", TokenErrorKind.UnknownProperty, TokenErrorSeverity.Warning, "invalid-color", 10, 5)]
    [InlineData("token-name/token-name-curly-brace.json", TokenErrorKind.InvalidName, TokenErrorSeverity.Error, "group", 5, 5)]
    [InlineData("token-name/token-name-period.json", TokenErrorKind.InvalidName, TokenErrorSeverity.Error, "group", 5, 5)]
    [InlineData("token-name/token-name-starts-with-dollar.json", TokenErrorKind.UnknownProperty, TokenErrorSeverity.Warning, "group", 5, 5)]
    public void Dtcg_negative_fixture_in_the_tree_scope_reports_its_finding(
        string input, TokenErrorKind kind, TokenErrorSeverity lenient, string path, int line, int column)
    {
        var name = DtcgFormatSuite.Folder + "negative/" + input;
        DtcgNegatives.ShouldContain(name);

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(Fixture.ReadBytes(name), new TokenLoadOptions { Strict = strict });

            document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
                .ShouldBe([(kind, strict ? TokenErrorSeverity.Error : lenient, (string?)path, line, column)], strict ? "Strict" : "lenient");
        }
    }

    private static bool StartsWithUtf8Bom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    private static byte[] Saved(TokenDocument document)
    {
        using var destination = new MemoryStream();
        document.Save(destination);
        return destination.ToArray();
    }
}

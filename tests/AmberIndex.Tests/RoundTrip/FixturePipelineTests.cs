using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// Proves the fixture pipeline delivers the committed bytes unchanged (no line-ending conversion by git,
/// no BOM added or stripped by the build) on every test target. The round-trip tests compare saved output
/// against these bytes, so a pipeline that altered them would make every round-trip result meaningless.
/// The exact bytes of every fixture are pinned by <see cref="CorpusDriftTests"/> (its SHA-256 manifest) and
/// <see cref="VendoredFixtureTests"/> (upstream blob ids); these tests pin the shapes the names promise.
/// </summary>
public sealed class FixturePipelineTests
{
    private const string LfFixture = "number-lf-2space.tokens.json";
    private const string CrlfBomFixture = "number-crlf-4space-bom-no-final-newline.tokens.json";

    private const byte Cr = 0x0D;
    private const byte Lf = 0x0A;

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
    public void Every_fixture_loads_without_a_document_error_and_keeps_its_exact_bytes(string name)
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
    }

    private static bool StartsWithUtf8Bom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
}

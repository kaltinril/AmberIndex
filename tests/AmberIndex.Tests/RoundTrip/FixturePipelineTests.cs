using System;
using System.Security.Cryptography;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// Proves the fixture pipeline delivers the committed bytes unchanged (no line-ending conversion by git,
/// no BOM added or stripped by the build) on every test target. The round-trip tests compare saved output
/// against these bytes, so a pipeline that altered them would make every round-trip result meaningless.
/// </summary>
public sealed class FixturePipelineTests
{
    private const string LfFixture = "number-lf-2space.tokens.json";
    private const string CrlfBomFixture = "number-crlf-4space-bom-no-final-newline.tokens.json";

    private const byte Cr = 0x0D;
    private const byte Lf = 0x0A;

    [Theory]
    [InlineData(LfFixture, 281, "A9150D2DE2263865261948DF3B6B81EA31A763A27FD134CE25C7E8547BA8D6BE")]
    [InlineData(CrlfBomFixture, 295, "D529CF6ADA4DDC24E4416A0C550CB5C430C22B07940471ECE5753604AA6264A0")]
    public void Embedded_fixture_is_byte_identical_to_the_committed_file(string name, int expectedLength, string expectedSha256)
    {
        var bytes = Fixture.ReadBytes(name);

        bytes.Length.ShouldBe(expectedLength);
        Sha256Hex(bytes).ShouldBe(expectedSha256);
    }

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
    public void Fixture_names_are_relative_slash_separated_and_exclude_the_readme()
    {
        Fixture.Names.ShouldContain(LfFixture);
        Fixture.Names.ShouldContain(CrlfBomFixture);
        Fixture.Names.ShouldNotContain("README.md");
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

    private static string Sha256Hex(byte[] bytes)
    {
        using var sha256 = SHA256.Create();
        return BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", string.Empty);
    }
}

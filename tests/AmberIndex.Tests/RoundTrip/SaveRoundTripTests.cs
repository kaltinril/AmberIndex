using System;
using System.IO;
using System.Text;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// The untouched round trip (T03.1.1, design "Untouched round trip is byte-identical"): every fixture, vendored corpus
/// included, loads and saves to exactly its input bytes through <see cref="TokenDocument.Save(Stream)"/>,
/// <see cref="TokenDocument.ToUtf8Bytes"/> and <see cref="TokenDocument.ToString"/>, in both modes, compared as raw
/// bytes and never as parsed JSON. A document that cannot be read saves its original bytes too (object model section 2).
/// </summary>
public sealed class SaveRoundTripTests
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static TheoryData<string> AllFixtures { get; } = new(Fixture.Names);

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_saves_its_exact_bytes(string name)
    {
        var input = Fixture.ReadBytes(name);

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(input, new TokenLoadOptions { Strict = strict });

            Saved(document).ShouldBe(input, $"Save, Strict = {strict}");
            document.ToUtf8Bytes().ShouldBe(input, $"ToUtf8Bytes, Strict = {strict}");
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_loaded_from_a_stream_saves_its_exact_bytes(string name)
    {
        var input = Fixture.ReadBytes(name);

        TokenDocument document;
        using (var stream = Fixture.OpenRead(name))
        {
            document = TokenDocument.Load(stream);
        }

        Saved(document).ShouldBe(input);
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_as_a_string_round_trips_through_ToString(string name)
    {
        var input = Fixture.ReadBytes(name);
        var text = StrictUtf8.GetString(input);

        var document = TokenDocument.Load(text);

        document.ToString().ShouldBe(text);
        document.ToUtf8Bytes().ShouldBe(input);
        TokenDocument.Load(input).ToString().ShouldBe(text);
    }

    [Fact]
    public void ToString_keeps_a_bom_as_a_leading_U_FEFF()
    {
        var input = Fixture.ReadBytes("bom-lf.tokens.json");

        var text = TokenDocument.Load(input).ToString();

        text[0].ShouldBe('﻿');
        TokenDocument.Load(text).ToUtf8Bytes().ShouldBe(input);
    }

    [Theory]
    [InlineData("{\"a\": ")]
    [InlineData("[1, 2]")]
    [InlineData("")]
    [InlineData("  // only a comment\n")]
    [InlineData("{\"a\" /*c*/ : 1}")]
    [InlineData("{\n  // a line separator \u2028 in a comment\n  \"a\": 1\n}\n")]
    [InlineData("{\"a\": 1} {\"b\": 2}")]
    public void A_document_that_cannot_be_read_saves_its_original_bytes(string json)
    {
        var input = Bytes.Utf8(json);

        var document = TokenDocument.Load(input);

        document.Root.ShouldBeNull();
        Saved(document).ShouldBe(input);
        document.ToUtf8Bytes().ShouldBe(input);
        document.ToString().ShouldBe(json);
    }

    [Theory]
    [InlineData("FF FE 7B 00 7D 00")]
    [InlineData("7B 22 61 22 3A 20 22 C3 22 7D")]
    [InlineData("EF BB BF 7B 7D EF BB BF")]
    public void Undecodable_or_misencoded_bytes_save_unchanged(string hex)
    {
        var input = Bytes.Hex(hex);

        var document = TokenDocument.Load(input);

        document.Errors.Count.ShouldBe(1);
        Saved(document).ShouldBe(input);
        document.ToUtf8Bytes().ShouldBe(input);
    }

    [Fact]
    public void Save_writes_at_the_current_position_and_leaves_the_stream_open()
    {
        var input = Fixture.ReadBytes("number-lf-2space.tokens.json");
        var document = TokenDocument.Load(input);
        using var destination = new MemoryStream();
        destination.WriteByte(0x2A);

        document.Save(destination);

        destination.CanWrite.ShouldBeTrue();
        destination.ToArray().ShouldBe(Bytes.Concat(new byte[] { 0x2A }, input));
    }

    [Fact]
    public void ToUtf8Bytes_returns_a_copy_the_caller_may_change()
    {
        var input = Fixture.ReadBytes("number-lf-2space.tokens.json");
        var document = TokenDocument.Load(input);

        var first = document.ToUtf8Bytes();
        first[0] = 0x00;

        document.ToUtf8Bytes().ShouldBe(input);
        Saved(document).ShouldBe(input);
    }

    [Fact]
    public void Save_null_stream_throws_ArgumentNullException()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.Save(null!)).ParamName.ShouldBe("destination");
    }

    [Fact]
    public void Save_to_a_stream_that_cannot_write_throws_ArgumentException()
    {
        var document = TokenDocument.Load("{}");
        using var readOnly = new MemoryStream(new byte[8], writable: false);

        Should.Throw<ArgumentException>(() => document.Save(readOnly)).ParamName.ShouldBe("destination");
    }

    private static byte[] Saved(TokenDocument document)
    {
        using var destination = new MemoryStream();
        document.Save(destination);
        return destination.ToArray();
    }
}

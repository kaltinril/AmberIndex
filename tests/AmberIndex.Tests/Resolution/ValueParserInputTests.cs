using System;
using System.Linq;
using System.Text;
using AmberIndex.Internal.Values;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// What every single-value parser does with input that is not usable text: <c>default(RawTokenValue)</c>, bytes that
/// are not one well-formed JSON value, and strings that cannot be decoded. Parsers report, never throw.
/// </summary>
public sealed class ValueParserInputTests
{
    // Every string position each parser reads, holding an escaped lone surrogate, which no string can decode to.
    public static TheoryData<string, string> EscapedLoneSurrogates => new()
    {
        { "dimension", "{\"value\": 1, \"unit\": \"\\ud800\"}" },
        { "dimension", "{\"\\ud800\": 1, \"value\": 1, \"unit\": \"px\"}" },
        { "dimension", "{\"value\": \"\\ud800\", \"unit\": \"px\"}" },
        { "dimension", "\"\\ud800px\"" },
        { "duration", "{\"value\": 1, \"unit\": \"\\udc00\"}" },
        { "duration", "\"1\\udc00ms\"" },
        { "color", "{\"colorSpace\": \"\\ud800\", \"components\": [0, 0, 0]}" },
        { "color", "{\"colorSpace\": \"srgb\", \"components\": [\"\\ud800\", 0, 0]}" },
        { "color", "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"hex\": \"\\ud800\"}" },
        { "color", "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": \"\\ud800\"}" },
        { "color", "\"\\ud800\"" },
        { "fontWeight", "\"\\ud800\"" },
        { "fontFamily", "\"\\ud800\"" },
        { "fontFamily", "[\"Arial\", \"\\ud800\"]" },
        { "cubicBezier", "[\"\\ud800\", 0, 1, 1]" },
        { "cubicBezier", "\"\\ud800\"" },
    };

    // The same positions holding a raw 0xFF byte (never valid in UTF-8), written here as '|'.
    public static TheoryData<string, string> InvalidUtf8 => new()
    {
        { "dimension", "{\"value\": 1, \"unit\": \"p|\"}" },
        { "dimension", "{\"|\": 1, \"value\": 1, \"unit\": \"px\"}" },
        { "duration", "\"1|ms\"" },
        { "color", "{\"colorSpace\": \"srgb|\", \"components\": [0, 0, 0]}" },
        { "color", "{\"colorSpace\": \"srgb\", \"components\": [\"n|\", 0, 0]}" },
        { "color", "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"hex\": \"#|\"}" },
        { "color", "\"#|\"" },
        { "fontWeight", "\"bo|\"" },
        { "fontFamily", "\"Ar|al\"" },
        { "fontFamily", "[\"Ar|al\"]" },
        { "cubicBezier", "[\"|\", 0, 1, 1]" },
    };

    [Fact]
    public void Default_raw_value_is_malformed_for_every_parser()
    {
        var raw = default(RawTokenValue);

        new[]
        {
            Error(TokenValueParsers.TryParseDimension(raw, out _, out var dimension), dimension),
            Error(TokenValueParsers.TryParseDuration(raw, out _, out var duration), duration),
            Error(TokenValueParsers.TryParseColor(raw, out _, out var color), color),
            Error(TokenValueParsers.TryParseFontWeight(raw, out _, out var fontWeight), fontWeight),
            Error(TokenValueParsers.TryParseFontFamily(raw, out _, out var fontFamily), fontFamily),
            Error(TokenValueParsers.TryParseCubicBezier(raw, out _, out var cubicBezier), cubicBezier),
        }.ShouldAllBe(result => result == "False MalformedJson");
    }

    [Theory]
    [InlineData("{\"value\": 1, \"unit\": ")]
    [InlineData("[0.42, 0, 0.58")]
    [InlineData("{\"value\" 1}")]
    public void Truncated_or_broken_text_is_malformed_for_every_parser(string text)
    {
        var raw = new RawTokenValue(Encoding.UTF8.GetBytes(text), 0, Encoding.UTF8.GetByteCount(text), null);

        new[]
        {
            Error(TokenValueParsers.TryParseDimension(raw, out _, out var dimension), dimension),
            Error(TokenValueParsers.TryParseDuration(raw, out _, out var duration), duration),
            Error(TokenValueParsers.TryParseColor(raw, out _, out var color), color),
            Error(TokenValueParsers.TryParseFontWeight(raw, out _, out var fontWeight), fontWeight),
            Error(TokenValueParsers.TryParseFontFamily(raw, out _, out var fontFamily), fontFamily),
            Error(TokenValueParsers.TryParseCubicBezier(raw, out _, out var cubicBezier), cubicBezier),
        }.ShouldAllBe(result => result == "False MalformedJson");
    }

    [Theory]
    [MemberData(nameof(EscapedLoneSurrogates))]
    public void Escaped_lone_surrogate_is_an_invalid_string_and_never_throws(string type, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);

        var result = Should.NotThrow(() => Parse(type, new RawTokenValue(bytes, 0, bytes.Length, type)));

        result.ShouldBe("False InvalidString");
    }

    [Theory]
    [MemberData(nameof(InvalidUtf8))]
    public void Invalid_UTF8_inside_a_string_is_an_invalid_string_and_never_throws(string type, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json).Select(b => b == (byte)'|' ? (byte)0xFF : b).ToArray();

        var result = Should.NotThrow(() => Parse(type, new RawTokenValue(bytes, 0, bytes.Length, type)));

        result.ShouldBe("False InvalidString");
    }

    private static string Parse(string type, RawTokenValue raw)
    {
        ValueParseError error;
        var ok = type switch
        {
            "dimension" => TokenValueParsers.TryParseDimension(raw, out _, out error),
            "duration" => TokenValueParsers.TryParseDuration(raw, out _, out error),
            "color" => TokenValueParsers.TryParseColor(raw, out _, out error),
            "fontWeight" => TokenValueParsers.TryParseFontWeight(raw, out _, out error),
            "fontFamily" => TokenValueParsers.TryParseFontFamily(raw, out _, out error),
            "cubicBezier" => TokenValueParsers.TryParseCubicBezier(raw, out _, out error),
            _ => throw new ArgumentException($"'{type}' is not a single-value type.", nameof(type)),
        };
        return Error(ok, error);
    }

    private static string Error(bool ok, ValueParseError error) => ok + " " + error;
}

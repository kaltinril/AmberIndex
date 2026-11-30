using System;
using System.Linq;
using System.Text;
using AmberIndex.Internal.Values;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// What every value parser, single-value and composite, does with input that is not usable text:
/// <c>default(RawTokenValue)</c>, bytes that are not one well-formed JSON value, strings that cannot be decoded and
/// nesting deeper than the reader allows. Parsers report, never throw.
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
        { "strokeStyle", "\"\\ud800\"" },
        { "strokeStyle", "{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"\\ud800\"}" },
        { "strokeStyle", "{\"dashArray\": [{\"value\": 1, \"unit\": \"\\ud800\"}], \"lineCap\": \"round\"}" },
        { "border", "{\"\\ud800\": 1, \"color\": \"#000\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}" },
        { "border", "{\"color\": \"#000\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"\\ud800\"}" },
        { "transition", "{\"duration\": \"\\udc00\", \"delay\": \"0ms\", \"timingFunction\": [0, 0, 1, 1]}" },
        { "shadow", "[\"\\ud800\"]" },
        { "shadow", "{\"color\": \"#000\", \"offsetX\": \"0px\", \"offsetY\": \"0px\", \"blur\": \"0px\", \"spread\": \"0px\", \"inset\": \"\\ud800\"}" },
        { "gradient", "[{\"color\": \"#000\", \"position\": \"\\ud800\"}]" },
        { "gradient", "\"\\ud800\"" },
        { "typography", "{\"fontFamily\": [\"a\", \"\\ud800\"], \"fontSize\": \"1px\", \"fontWeight\": 400, \"letterSpacing\": \"0px\", \"lineHeight\": 1}" },
        { "typography", "{\"fontFamily\": \"a\", \"fontSize\": \"1px\", \"fontWeight\": 400, \"letterSpacing\": \"0px\", \"lineHeight\": 1, \"\\ud800\": 0}" },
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
        { "strokeStyle", "\"sol|d\"" },
        { "strokeStyle", "{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"r|und\"}" },
        { "border", "{\"color\": \"#000\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\", \"|\": 0}" },
        { "transition", "{\"duration\": \"0ms\", \"delay\": \"0|s\", \"timingFunction\": [0, 0, 1, 1]}" },
        { "shadow", "[\"{|}\"]" },
        { "gradient", "[{\"color\": \"#00|\", \"position\": 0}]" },
        { "typography", "{\"fontFamily\": \"|\", \"fontSize\": \"1px\", \"fontWeight\": 400, \"letterSpacing\": \"0px\", \"lineHeight\": 1}" },
    };

    public static TheoryData<string> CompositeTypes => new() { "strokeStyle", "border", "transition", "shadow", "gradient", "typography" };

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
            Error(TokenValueParsers.TryParseStrokeStyle(raw, out _, out var strokeStyle, out _), strokeStyle),
            Error(TokenValueParsers.TryParseBorder(raw, out _, out var border, out _), border),
            Error(TokenValueParsers.TryParseTransition(raw, out _, out var transition, out _), transition),
            Error(TokenValueParsers.TryParseShadow(raw, out _, out var shadow, out _), shadow),
            Error(TokenValueParsers.TryParseGradient(raw, out _, out var gradient, out _), gradient),
            Error(TokenValueParsers.TryParseTypography(raw, out _, out var typography, out _), typography),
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
            Error(TokenValueParsers.TryParseStrokeStyle(raw, out _, out var strokeStyle, out _), strokeStyle),
            Error(TokenValueParsers.TryParseBorder(raw, out _, out var border, out _), border),
            Error(TokenValueParsers.TryParseTransition(raw, out _, out var transition, out _), transition),
            Error(TokenValueParsers.TryParseShadow(raw, out _, out var shadow, out _), shadow),
            Error(TokenValueParsers.TryParseGradient(raw, out _, out var gradient, out _), gradient),
            Error(TokenValueParsers.TryParseTypography(raw, out _, out var typography, out _), typography),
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

    [Theory]
    [MemberData(nameof(CompositeTypes))]
    public void Nesting_deeper_than_the_reader_allows_is_malformed_and_never_throws(string type)
    {
        // 200 levels inside a member, past the reader's default depth limit of 64.
        var json = "{\"extra\": " + new string('[', 200) + new string(']', 200) + "}";
        var bytes = Encoding.UTF8.GetBytes(json);

        var result = Should.NotThrow(() => Parse(type, new RawTokenValue(bytes, 0, bytes.Length, type)));

        result.ShouldBe("False MalformedJson");
    }

    [Theory]
    [MemberData(nameof(CompositeTypes))]
    public void Deep_nesting_within_the_limit_never_throws(string type)
    {
        // 60 levels inside an extra member: legal JSON, kept raw, so the value is judged on its own members.
        var deep = new string('[', 60) + new string(']', 60);
        var json = type switch
        {
            "strokeStyle" => "{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"round\", \"extra\": " + deep + "}",
            "border" => "{\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}, \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\", \"extra\": " + deep + "}",
            "transition" => "{\"duration\": {\"value\": 1, \"unit\": \"ms\"}, \"delay\": {\"value\": 0, \"unit\": \"ms\"}, \"timingFunction\": [0, 0, 1, 1], \"extra\": " + deep + "}",
            "shadow" => "[{\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}, \"offsetX\": {\"value\": 0, \"unit\": \"px\"}, \"offsetY\": {\"value\": 0, \"unit\": \"px\"}, \"blur\": {\"value\": 0, \"unit\": \"px\"}, \"spread\": {\"value\": 0, \"unit\": \"px\"}, \"extra\": " + deep + "}]",
            "gradient" => "[{\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}, \"position\": 0, \"extra\": " + deep + "}]",
            _ => "{\"fontFamily\": \"a\", \"fontSize\": {\"value\": 1, \"unit\": \"px\"}, \"fontWeight\": 400, \"letterSpacing\": {\"value\": 0, \"unit\": \"px\"}, \"lineHeight\": 1, \"extra\": " + deep + "}",
        };
        var bytes = Encoding.UTF8.GetBytes(json);

        var result = Should.NotThrow(() => Parse(type, new RawTokenValue(bytes, 0, bytes.Length, type)));

        result.ShouldBe("True UnknownMember");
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
            "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(raw, out _, out error, out _),
            "border" => TokenValueParsers.TryParseBorder(raw, out _, out error, out _),
            "transition" => TokenValueParsers.TryParseTransition(raw, out _, out error, out _),
            "shadow" => TokenValueParsers.TryParseShadow(raw, out _, out error, out _),
            "gradient" => TokenValueParsers.TryParseGradient(raw, out _, out error, out _),
            "typography" => TokenValueParsers.TryParseTypography(raw, out _, out error, out _),
            _ => throw new ArgumentException($"'{type}' is not a value type.", nameof(type)),
        };
        return Error(ok, error);
    }

    private static string Error(bool ok, ValueParseError error) => ok + " " + error;
}

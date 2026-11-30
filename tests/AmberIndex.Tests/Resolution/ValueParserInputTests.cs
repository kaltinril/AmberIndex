using System.Text;
using AmberIndex.Internal.Values;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// What every single-value parser does with input the reader never produces: <c>default(RawTokenValue)</c> and
/// bytes that are not one well-formed JSON value. Parsers report, never throw.
/// </summary>
public sealed class ValueParserInputTests
{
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

    private static string Error(bool ok, ValueParseError error) => ok + " " + error;
}

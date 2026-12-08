using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// A <c>color</c> written as <c>"#rrggbb"</c> or <c>"#rrggbbaa"</c>, the form <see cref="TokenColorForm.Hex"/> writes, is
/// read as <c>srgb</c> with no finding; under Strict it is still a <see cref="TokenErrorKind.LegacyValueForm"/> error,
/// because the 2025.10 format writes colors as objects. The short forms (<c>#rgb</c>, <c>#rgba</c>) keep the warning.
/// </summary>
public sealed class HexStringColorTests
{
    [Theory]
    [InlineData("\"#9c0606\"", 156, 6, 6, 255)]
    [InlineData("\"#9C0606\"", 156, 6, 6, 255)]
    [InlineData("\"#00ff0080\"", 0, 255, 0, 128)]
    public void A_six_or_eight_digit_hex_string_is_read_with_no_finding_and_is_an_error_under_Strict(string value, int r, int g, int b, int a)
    {
        var json = "{\"t\": {\"$type\": \"color\", \"$value\": " + value + "}}";

        var lenient = Set(json);
        lenient.Errors.ShouldBeEmpty();
        lenient.GetColor("t").ShouldBe(new TokenColor(TokenColorSpace.Srgb, r / 255d, g / 255d, b / 255d, a / 255d));

        var strict = new TokenSet();
        strict.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = true }));
        strict.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, TokenErrorSeverity.Error, (string?)"t")]);
        strict.GetColor("t").ShouldBe(lenient.GetColor("t"));
    }

    [Theory]
    [InlineData("\"#f00\"")]
    [InlineData("\"#f008\"")]
    public void A_short_hex_string_keeps_the_LegacyValueForm_warning(string value)
    {
        var set = Set("{\"t\": {\"$type\": \"color\", \"$value\": " + value + "}}");

        set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, TokenErrorSeverity.Warning, (string?)"t")]);
    }

    [Fact]
    public void A_composite_with_a_hex_string_color_reports_nothing_and_an_error_under_Strict()
    {
        const string Json = """{"b": {"$type": "border", "$value": {"color": "#ff0000", "width": {"value": 1, "unit": "px"}, "style": "solid"}}}""";

        Set(Json).Errors.ShouldBeEmpty();

        var strict = new TokenSet();
        strict.AddLayer(TokenDocument.Load(Json, new TokenLoadOptions { Strict = true }));
        strict.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, TokenErrorSeverity.Error, (string?)"b")]);
    }

    // A hex color first in member order does not hide a later member's older form.
    [Fact]
    public void A_composite_with_a_hex_color_and_an_older_form_dimension_still_warns()
    {
        var set = Set("""{"b": {"$type": "border", "$value": {"color": "#ff0000", "width": "1px", "style": "solid"}}}""");

        set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, TokenErrorSeverity.Warning, (string?)"b")]);
    }

    [Fact]
    public void An_alias_to_a_hex_string_color_reads_it_with_no_finding()
    {
        var set = Set("""{"$type": "color", "a": {"$value": "#ff0000"}, "b": {"$value": "{a}"}, "s": {"$type": "shadow", "$value": {"color": "{a}", "offsetX": {"value": 0, "unit": "px"}, "offsetY": {"value": 0, "unit": "px"}, "blur": {"value": 0, "unit": "px"}, "spread": {"value": 0, "unit": "px"}}}}""");

        set.Errors.ShouldBeEmpty();
        set.GetColor("b").ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
    }
}

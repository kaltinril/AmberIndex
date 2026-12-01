using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// What is left of Phase 02's cheap checks (T02.7.3) once Phase 10 types every official type: a string where a
/// <c>color</c>, <c>dimension</c> or <c>duration</c> has an object, and that is not the pre-2025.10 form either (which is
/// read, <see cref="LegacyValueFormTests"/>), keeps the <see cref="TokenErrorKind.TypeMismatch"/> Violation (a warning by
/// default, an error under Strict) and the token keeps its raw value in both modes. Values of each type's shape report
/// nothing.
/// </summary>
public sealed class CheapValueCheckTests
{
    [Theory]
    [InlineData("color", "\"red\"")]
    [InlineData("dimension", "\"16em\"")]
    [InlineData("duration", "\"fast\"")]
    public void A_value_outside_its_official_type_is_a_Violation(string type, string value)
    {
        var json = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Column)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t", json.IndexOf("$value", System.StringComparison.Ordinal) + 10)],
                $"{type} {value}, strict: {strict}");
            set.GetRaw("t").GetRawText().ShouldBe(value);
        }
    }

    [Theory]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}")]
    [InlineData("dimension", "{\"value\": 16, \"unit\": \"rem\"}")]
    [InlineData("dimension", "{\"value\": {\"$ref\": \"#/n/$value\"}, \"unit\": \"px\"}")]
    [InlineData("fontFamily", "\"Inter\"")]
    [InlineData("fontFamily", "[\"Inter\", \"sans-serif\"]")]
    [InlineData("fontWeight", "700")]
    [InlineData("fontWeight", "\"semi-bold\"")]
    [InlineData("duration", "{\"value\": 0.5, \"unit\": \"s\"}")]
    [InlineData("cubicBezier", "[0, 0, 1, 1]")]
    public void A_value_of_its_official_type_s_shape_reports_nothing(string type, string value)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(
            "{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}",
            new TokenLoadOptions { Strict = true }));

        set.Errors.ShouldBeEmpty();
    }

    // A string where the 2025.10 format has an object, and not the older string form either (spec 6.8, matrix A27): the
    // message says both, so the author gets a warning they can act on.
    [Theory]
    [InlineData("color", "\"red\"")]
    [InlineData("dimension", "\"16em\"")]
    [InlineData("duration", "\"fast\"")]
    public void A_string_where_an_object_belongs_is_named_against_the_older_string_form(string type, string value)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load("{\"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}"));

        var message = set.Errors.Single().Message;
        message.ShouldContain("before the 2025.10 format", Case.Sensitive);
        message.ShouldNotContain(value.Trim('"'), Case.Sensitive);
    }

    // A whole-value alias takes its target's checked value, so one cause is reported once, at the target.
    [Fact]
    public void An_alias_to_a_mis_shaped_token_reports_nothing_more()
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load("""{"$type": "dimension", "a": {"$value": "16em"}, "b": {"$value": "{a}"}}"""));

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"a")]);
        set.GetRaw("b").GetRawText().ShouldBe("\"16em\"");
    }

    // Non-standard and vendor types are not official, so nothing is checked.
    [Fact]
    public void A_non_standard_type_is_not_checked()
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load("""{"b": {"$type": "boolean", "$value": "yes"}}"""));

        set.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.UnknownType]);
    }
}

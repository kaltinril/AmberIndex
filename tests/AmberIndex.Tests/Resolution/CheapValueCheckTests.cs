using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// T02.7.3 (owner question 26; project_decisions.md, Diagnostics and Strict, ruled over the plan text on PR #39): before
/// Phase 10 resolves them, official types kept raw get the checks that are cheap to make, their JSON kind, the members
/// a measure needs and the enumerated keywords, each a <see cref="TokenErrorKind.TypeMismatch"/> reported as a Violation:
/// a warning by default, an error under Strict. Strict changes the severity only, so the token keeps its raw value in
/// both modes.
/// </summary>
public sealed class CheapValueCheckTests
{
    [Theory]
    [InlineData("color", "\"#ff0000\"")]
    [InlineData("dimension", "\"16px\"")]
    [InlineData("dimension", "{\"value\": 16}")]
    [InlineData("dimension", "{\"unit\": \"px\"}")]
    [InlineData("dimension", "{\"value\": \"16\", \"unit\": \"px\"}")]
    [InlineData("dimension", "{\"value\": 16, \"unit\": \"em\"}")]
    [InlineData("dimension", "{\"value\": 16, \"unit\": 1}")]
    [InlineData("dimension", "{\"value\": {\"not\": \"ref\"}, \"unit\": \"px\"}")]
    [InlineData("duration", "{\"value\": 200, \"unit\": {\"not\": \"ref\"}}")]
    [InlineData("fontFamily", "12")]
    [InlineData("fontWeight", "true")]
    [InlineData("fontWeight", "\"Bold\"")]
    [InlineData("duration", "\"200ms\"")]
    [InlineData("duration", "{\"value\": 200}")]
    [InlineData("duration", "{\"value\": 200, \"unit\": \"sec\"}")]
    [InlineData("cubicBezier", "{}")]
    [InlineData("strokeStyle", "\"wavy\"")]
    [InlineData("strokeStyle", "1")]
    [InlineData("border", "\"1px solid\"")]
    [InlineData("transition", "[]")]
    [InlineData("shadow", "\"none\"")]
    [InlineData("gradient", "{}")]
    [InlineData("typography", "\"Inter\"")]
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
    [InlineData("strokeStyle", "\"dashed\"")]
    [InlineData("strokeStyle", "{\"dashArray\": [], \"lineCap\": \"round\"}")]
    [InlineData("border", "{}")]
    [InlineData("transition", "{}")]
    [InlineData("shadow", "{}")]
    [InlineData("shadow", "[]")]
    [InlineData("gradient", "[]")]
    [InlineData("typography", "{}")]
    public void A_value_of_its_official_type_s_shape_reports_nothing(string type, string value)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(
            "{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}",
            new TokenLoadOptions { Strict = true }));

        set.Errors.ShouldBeEmpty();
    }

    // A string where the 2025.10 format has an object is most likely the older string form (spec 6.8, matrix A27), which
    // Phase 10 reads; the message says so, so an older file gets a warning it can act on.
    [Theory]
    [InlineData("color", "\"#ff0000\"")]
    [InlineData("dimension", "\"16px\"")]
    [InlineData("duration", "\"200ms\"")]
    public void A_string_where_an_object_belongs_is_named_as_the_older_string_form(string type, string value)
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
        set.AddLayer(TokenDocument.Load("""{"$type": "dimension", "a": {"$value": "16px"}, "b": {"$value": "{a}"}}"""));

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"a")]);
        set.GetRaw("b").GetRawText().ShouldBe("\"16px\"");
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

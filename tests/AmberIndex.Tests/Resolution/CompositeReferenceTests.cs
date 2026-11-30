using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// References inside composite values (spec 9, 9.1, 7.3). The composite parsers do not follow them: they fail with
/// <see cref="ValueParseError.UnresolvedReference"/> and list each one as a <see cref="ValueReference"/>, so the
/// resolver knows which sub-value to substitute and which type it must have.
/// </summary>
public sealed class CompositeReferenceTests
{
    private const string Black = "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}";
    private const string Px0 = "{\"value\": 0, \"unit\": \"px\"}";

    public static TheoryData<string, string> WholeValueReferences => new()
    {
        { "strokeStyle", "\"{stroke.focus}\"" },
        { "strokeStyle", "{\"$ref\": \"#/stroke/focus/$value\"}" },
        { "border", "\"{border.heavy}\"" },
        { "border", "{\"$ref\": \"#/border/heavy/$value\"}" },
        { "transition", "\"{transition.emphasis}\"" },
        { "shadow", "\"{shadow.medium}\"" },
        { "shadow", "{\"$ref\": \"#/shadow/medium/$value\"}" },
        { "gradient", "\"{gradient.brand}\"" },
        { "gradient", "{\"$ref\": \"#/gradient/brand/$value\"}" },
        { "typography", "\"{type.heading}\"" },
    };

    [Theory]
    [MemberData(nameof(WholeValueReferences))]
    public void Whole_value_reference_is_one_reference_to_a_token_of_the_same_type(string type, string json)
    {
        var (ok, error, references) = Parse(type, json);

        (ok, error).ShouldBe((false, ValueParseError.UnresolvedReference));
        Shape(references).ShouldBe([("", type, true)]);
        Text(json, references[0]).ShouldBe(json);
    }

    [Fact]
    public void Spec_example_49_dash_array_references_are_listed_by_element()
    {
        var (_, error, references) = Parse("strokeStyle", """
            {
              "dashArray": [
                "{dash-length-long}",
                "{dash-gap-short}",
                { "value": 0.125, "unit": "rem" },
                "{dash-gap-short}"
              ],
              "lineCap": "round"
            }
            """);

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/dashArray/0", "dimension", true), ("/dashArray/1", "dimension", true), ("/dashArray/3", "dimension", true)]);
    }

    [Fact]
    public void Spec_example_46_shadow_sub_value_references_are_listed_by_member()
    {
        var (_, error, references) = Parse("shadow", """
            {
              "color": "{color.shadow-050}",
              "offsetX": "{space.small}",
              "offsetY": "{space.small}",
              "blur": { "value": 1.5, "unit": "rem" },
              "spread": { "value": 0, "unit": "rem" }
            }
            """);

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/color", "color", true), ("/offsetX", "dimension", true), ("/offsetY", "dimension", true)]);
    }

    [Fact]
    public void Spec_example_54_mixed_shadow_array_lists_whole_shadows_and_inner_members()
    {
        var json = "[\"{base.shadow}\", {\"color\": \"{brand.accent}\", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + "}, \"{highlight.shadow}\"]";

        var (_, error, references) = Parse("shadow", json);

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/0", "shadow", true), ("/1/color", "color", true), ("/2", "shadow", true)]);
        references.Select(reference => Text(json, reference)).ShouldBe(["\"{base.shadow}\"", "\"{brand.accent}\"", "\"{highlight.shadow}\""]);
    }

    [Fact]
    public void Spec_example_57_gradient_references_are_listed_by_stop_and_member()
    {
        var (_, middleError, middle) = Parse("gradient", "[{\"color\": " + Black + ", \"position\": 0}, {\"color\": \"{brand-primary}\", \"position\": 0.5}, {\"color\": " + Black + ", \"position\": \"{position-end}\"}]");
        var (_, stopsError, stops) = Parse("gradient", "[\"{gradient.start-stop}\", {\"color\": \"{brand.secondary}\", \"position\": 0.333}, \"{gradient.end-stop}\"]");

        (middleError, stopsError).ShouldBe((ValueParseError.UnresolvedReference, ValueParseError.UnresolvedReference));
        Shape(middle).ShouldBe([("/1/color", "color", true), ("/2/position", "number", true)]);
        Shape(stops).ShouldBe([("/0", "gradient", true), ("/1/color", "color", true), ("/2", "gradient", true)]);
    }

    [Fact]
    public void Spec_example_58_typography_references_are_listed_by_member()
    {
        var (_, error, references) = Parse("typography", "{\"fontFamily\": \"{font.serif}\", \"fontSize\": \"{font.size.smallest}\", \"fontWeight\": \"{font.weight.normal}\", \"letterSpacing\": " + Px0 + ", \"lineHeight\": {\"$ref\": \"#/line/$value\"}}");

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/fontFamily", "fontFamily", true), ("/fontSize", "dimension", true), ("/fontWeight", "fontWeight", true), ("/lineHeight", "number", true)]);
    }

    [Fact]
    public void Transition_references_name_the_duration_and_cubic_bezier_types()
    {
        var (_, error, references) = Parse("transition", "{\"duration\": \"{motion.fast}\", \"delay\": {\"$ref\": \"#/motion/none/$value\"}, \"timingFunction\": \"{motion.ease}\"}");

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/duration", "duration", true), ("/delay", "duration", true), ("/timingFunction", "cubicBezier", true)]);
    }

    [Fact]
    public void Reference_inside_a_nested_stroke_style_is_listed_by_its_full_pointer()
    {
        var (_, error, references) = Parse("border", "{\"color\": \"{color.focusring}\", \"width\": " + Px0 + ", \"style\": {\"dashArray\": [\"{dash.long}\", " + Px0 + "], \"lineCap\": \"round\"}}");

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/color", "color", true), ("/style/dashArray/0", "dimension", true)]);
    }

    [Fact]
    public void Ref_object_inside_a_single_value_sub_value_lists_the_sub_value_as_holding_a_reference()
    {
        var json = "{\"color\": {\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/base/$value/components\"}}, \"width\": " + Px0 + ", \"style\": \"solid\"}";

        var (_, error, references) = Parse("border", json);

        error.ShouldBe(ValueParseError.UnresolvedReference);
        Shape(references).ShouldBe([("/color", "color", false)]);
        Text(json, references[0]).ShouldBe("{\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/base/$value/components\"}}");
    }

    [Fact]
    public void Ref_object_where_no_token_type_fits_has_no_type()
    {
        var (_, strokeError, stroke) = Parse("strokeStyle", "{\"dashArray\": {\"$ref\": \"#/strokeStyles/base/$value/dashArray\"}, \"lineCap\": {\"$ref\": \"#/cap\"}}");
        var (_, shadowError, shadow) = Parse("shadow", "{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + ", \"inset\": {\"$ref\": \"#/inset\"}}");

        (strokeError, shadowError).ShouldBe((ValueParseError.UnresolvedReference, ValueParseError.UnresolvedReference));
        Shape(stroke).ShouldBe([("/dashArray", (string?)null, true), ("/lineCap", null, true)]);
        Shape(shadow).ShouldBe([("/inset", (string?)null, true)]);
    }

    [Fact]
    public void Each_reference_records_its_syntax()
    {
        var json = "{\"color\": {\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/c\"}}, \"width\": {\"$ref\": \"#/w\"}, \"style\": \"{stroke.default}\"}";

        var (_, error, references) = Parse("border", json);

        error.ShouldBe(ValueParseError.UnresolvedReference);
        references.Select(reference => (reference.Pointer, reference.IsReference, reference.Syntax)).ShouldBe([
            ("/color", false, ValueReferenceSyntax.Pointer),
            ("/width", true, ValueReferenceSyntax.Pointer),
            ("/style", true, ValueReferenceSyntax.Curly),
        ]);
    }

    [Fact]
    public void Reference_spans_point_into_the_raw_value_with_comments_and_whitespace()
    {
        var json = "{ /* note */ \"width\" : \"{size.border}\" , \"color\": " + Black + ", \"style\":\n  \"{stroke.default}\" }";

        var (_, _, references) = Parse("border", json);

        references.Select(reference => (reference.Pointer, Text(json, reference))).ShouldBe([("/width", "\"{size.border}\""), ("/style", "\"{stroke.default}\"")]);
    }

    [Fact]
    public void Real_error_beside_a_reference_is_reported_instead_and_lists_no_reference()
    {
        // composite-json-pointer-missing-required.json: a substitution cannot supply the missing members.
        var (ok, error, references) = Parse("shadow", "{\"color\": {\"$ref\": \"#/colors/color/$value\"}, \"offsetX\": " + Px0 + "}");

        (ok, error, references.Count).ShouldBe((false, ValueParseError.MissingProperty, 0));
    }

    [Fact]
    public void Violation_beside_a_reference_is_reported_instead()
    {
        var (_, error, references) = Parse("border", "{\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"em\"}, \"style\": \"solid\"}");

        (error, references.Count).ShouldBe((ValueParseError.UnknownUnit, 0));
    }

    [Fact]
    public void Reference_written_before_a_later_duplicate_is_not_listed()
    {
        var (ok, error, references) = Parse("border", "{\"color\": \"{c}\", \"color\": " + Black + ", \"width\": " + Px0 + ", \"style\": \"solid\"}");

        (ok, error, references.Count).ShouldBe((true, ValueParseError.None, 0));
    }

    [Fact]
    public void Curly_brace_string_inside_a_single_value_sub_value_is_not_a_reference()
    {
        var (_, error, references) = Parse("border", "{\"color\": " + Black + ", \"width\": {\"value\": \"{n}\", \"unit\": \"px\"}, \"style\": \"solid\"}");

        (error, references.Count).ShouldBe((ValueParseError.ReferenceNotAllowed, 0));
    }

    [Fact]
    public void Successful_parse_lists_no_reference()
    {
        var (ok, _, references) = Parse("border", "{\"color\": " + Black + ", \"width\": " + Px0 + ", \"style\": \"solid\"}");

        (ok, references.Count).ShouldBe((true, 0));
    }

    private static IEnumerable<(string Pointer, string? Type, bool IsReference)> Shape(IReadOnlyList<ValueReference> references) =>
        references.Select(reference => (reference.Pointer, reference.Type, reference.IsReference));

    // The reference's bytes, taken from the value's UTF-8 text by its span.
    private static string Text(string json, ValueReference reference) =>
        Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(json), reference.Start, reference.Length);

    private static (bool Ok, ValueParseError Error, IReadOnlyList<ValueReference> References) Parse(string type, string json)
    {
        var raw = RawValues.InFile(json, type);
        ValueParseError error;
        IReadOnlyList<ValueReference> references;
        var ok = type switch
        {
            "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(raw, out _, out error, out references),
            "border" => TokenValueParsers.TryParseBorder(raw, out _, out error, out references),
            "transition" => TokenValueParsers.TryParseTransition(raw, out _, out error, out references),
            "shadow" => TokenValueParsers.TryParseShadow(raw, out _, out error, out references),
            "gradient" => TokenValueParsers.TryParseGradient(raw, out _, out error, out references),
            "typography" => TokenValueParsers.TryParseTypography(raw, out _, out error, out references),
            _ => throw new ArgumentException($"'{type}' is not a composite type.", nameof(type)),
        };
        return (ok, error, references);
    }
}

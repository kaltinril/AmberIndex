using System;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// F10.5 typed edits (T10.5.1): <c>SetValue</c> with a value of an official type rewrites only the parts of the
/// <c>$value</c> that change, keeping member order, formatting, comments, members the type does not define, and an alias
/// or <c>$ref</c> inside the value whose resolved part is unchanged. A part of another shape is written whole. The token
/// must have the type before and after; an unchanged value changes no text.
/// </summary>
public sealed class TypedEditTests
{
    [Fact]
    public void A_dimension_edit_rewrites_only_the_number()
    {
        const string Json = "{\n  \"gap\": {\n    \"$type\": \"dimension\",\n    \"$value\": {\n      \"unit\": \"px\", // kept\n      \"value\": 8,\n      \"note\": \"x\"\n    }\n  }\n}\n";
        var document = TokenDocument.Load(Json);

        document.SetValue("gap", new TokenDimension(12, TokenDimensionUnit.Px)).Error.ShouldBeNull();

        document.ToString().ShouldBe(Json.Replace("\"value\": 8", "\"value\": 12"));
    }

    [Fact]
    public void An_unchanged_value_changes_no_text()
    {
        var document = TokenDocument.Load("""{"gap": {"$type": "dimension", "$value": {"value": 8.0, "unit": "px"}}}""");

        document.SetValue("gap", new TokenDimension(8, TokenDimensionUnit.Px)).Error.ShouldBeNull();

        document.Version.ShouldBe(0);
    }

    // Spec 6.8 legacy string, or any other shape: the value is written whole, on one line.
    [Fact]
    public void A_value_of_another_shape_is_written_whole()
    {
        var document = TokenDocument.Load("""{"gap": {"$type": "dimension", "$value": "8px"}}""");

        document.SetValue("gap", new TokenDimension(1.5, TokenDimensionUnit.Rem)).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"gap": {"$type": "dimension", "$value": {"value": 1.5, "unit": "rem"}}}""");
    }

    [Fact]
    public void A_color_edit_keeps_an_alpha_of_1_already_written_and_writes_only_changed_components()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0], "alpha": 1}}}""");

        document.SetValue("c", new TokenColor(TokenColorSpace.Srgb, 1, 0.5, null)).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0.5, "none"], "alpha": 1}}}""");
    }

    // A component that was written as a $ref and is unchanged keeps its reference.
    [Fact]
    public void A_reference_inside_the_value_whose_part_is_unchanged_is_kept()
    {
        const string Json = """{"n": {"$type": "number", "$value": 0.5}, "c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [{"$ref": "#/n/$value"}, 0, 0]}}}""";
        var document = TokenDocument.Load(Json);

        document.SetValue("c", new TokenColor(TokenColorSpace.Srgb, 0.5, 0, 1)).Error.ShouldBeNull();

        document.ToString().ShouldBe(Json.Replace(", 0, 0]", ", 0, 1]"));
    }

    // A composite: only the sub-value that changes; aliases of unchanged sub-values stay.
    [Fact]
    public void A_border_edit_rewrites_only_the_changed_sub_value_and_keeps_aliases()
    {
        const string Json = """
            {"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}},
             "b": {"$type": "border", "$value": {
               "color": "{c}",
               "width": {"value": 1, "unit": "px"},
               "style": "solid"
             }}}
            """;
        var document = TokenDocument.Load(Json);
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(Json));
        var current = set.GetBorder("b");

        document.SetValue("b", new TokenBorder(current.Color, new TokenDimension(2, TokenDimensionUnit.Px), new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed))).Error.ShouldBeNull();

        document.ToString().ShouldBe(Json.Replace("\"value\": 1, \"unit\"", "\"value\": 2, \"unit\"").Replace("\"solid\"", "\"dashed\""));
    }

    [Fact]
    public void Every_typed_value_round_trips_through_its_edit()
    {
        const string Json = """
            {"d": {"$type": "duration", "$value": {"value": 1, "unit": "s"}}, "w": {"$type": "fontWeight", "$value": 400},
             "f": {"$type": "fontFamily", "$value": "Inter"}, "e": {"$type": "cubicBezier", "$value": [0, 0, 1, 1]},
             "s": {"$type": "strokeStyle", "$value": "solid"}, "t": {"$type": "transition", "$value": {"duration": {"value": 1, "unit": "s"}, "delay": {"value": 0, "unit": "ms"}, "timingFunction": [0, 0, 1, 1]}},
             "sh": {"$type": "shadow", "$value": [{"color": {"colorSpace": "srgb", "components": [0, 0, 0]}, "offsetX": {"value": 1, "unit": "px"}, "offsetY": {"value": 1, "unit": "px"}, "blur": {"value": 1, "unit": "px"}, "spread": {"value": 1, "unit": "px"}}]},
             "g": {"$type": "gradient", "$value": [{"color": {"colorSpace": "srgb", "components": [0, 0, 0]}, "position": 0}]},
             "ty": {"$type": "typography", "$value": {"fontFamily": "Inter", "fontSize": {"value": 16, "unit": "px"}, "fontWeight": 400, "letterSpacing": {"value": 0, "unit": "px"}, "lineHeight": 1.5}}}
            """;
        var document = TokenDocument.Load(Json);
        var black = new TokenColor(TokenColorSpace.Srgb, 0, 0, 0);
        var px = new TokenDimension(2, TokenDimensionUnit.Px);
        var duration = new TokenDuration(250, TokenDurationUnit.Milliseconds);
        var weight = new TokenFontWeight(700, "bold");
        var family = new TokenFontFamily("Inter", "sans-serif");
        var bezier = new TokenCubicBezier(0.42, 0, 0.58, 1);
        var style = new TokenStrokeStyle([px, px], TokenLineCap.Round);
        var transition = new TokenTransition(duration, duration, bezier);
        var shadow = new TokenShadow(new TokenShadowItem(black, px, px, px, px, inset: true), new TokenShadowItem(black, px, px, px, px));
        var gradient = new TokenGradient(new TokenGradientStop(black, 0), new TokenGradientStop(black, 1));
        var typography = new TokenTypography(family, px, weight, px, 1.2);

        document.SetValue("d", duration).Error.ShouldBeNull();
        document.SetValue("w", weight).Error.ShouldBeNull();
        document.SetValue("f", family).Error.ShouldBeNull();
        document.SetValue("e", bezier).Error.ShouldBeNull();
        document.SetValue("s", style).Error.ShouldBeNull();
        document.SetValue("t", transition).Error.ShouldBeNull();
        document.SetValue("sh", shadow).Error.ShouldBeNull();
        document.SetValue("g", gradient).Error.ShouldBeNull();
        document.SetValue("ty", typography).Error.ShouldBeNull();

        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(document.ToUtf8Bytes()));
        set.Errors.ShouldBeEmpty();
        set.GetDuration("d").ShouldBe(duration);
        set.GetFontWeight("w").ShouldBe(weight);
        set.GetFontFamily("f").ShouldBe(family);
        set.GetCubicBezier("e").ShouldBe(bezier);
        set.GetStrokeStyle("s").ShouldBe(style);
        set.GetTransition("t").ShouldBe(transition);
        set.GetShadow("sh").ShouldBe(shadow);
        set.GetGradient("g").ShouldBe(gradient);
        set.GetTypography("ty").ShouldBe(typography);
    }

    [Fact]
    public void A_typed_edit_on_a_token_of_another_type_is_refused()
    {
        var document = TokenDocument.Load("""{"n": {"$type": "number", "$value": 1}}""");

        var error = EditAssert.Refused(document, d => d.SetValue("n", new TokenDimension(1, TokenDimensionUnit.Px)), TokenErrorKind.TypeMismatch);

        error.Message.ShouldContain("not a dimension token", Case.Sensitive);
        Should.Throw<ArgumentException>(() => document.SetValue("n", default(TokenFontWeight)));
        Should.Throw<ArgumentNullException>(() => document.SetValue(null!, new TokenDimension(1, TokenDimensionUnit.Px)));
    }

    // A token set over the document sees the edit and raises its handle's event.
    [Fact]
    public void A_typed_edit_updates_a_token_set_and_its_typed_handle()
    {
        var document = TokenDocument.Load("""{"gap": {"$type": "dimension", "$value": {"value": 8, "unit": "px"}}}""");
        var set = new TokenSet();
        set.AddLayer(document);
        var gap = set.Dimension("gap");
        var changes = 0;
        gap.Changed += (_, _) => changes++;

        document.SetValue("gap", new TokenDimension(10, TokenDimensionUnit.Px)).Error.ShouldBeNull();

        gap.Value.Value.ShouldBe(10);
        changes.ShouldBe(1);
    }
}

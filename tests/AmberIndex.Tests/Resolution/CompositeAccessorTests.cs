using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.4: the composite types read through <see cref="TokenSet"/> (spec 9.3 to 9.8), each sub-value with its own type's
/// value, aliases and <c>{"$ref"}</c> objects inside the value substituted first. A shadow or gradient array element
/// that aliases a one-item array stands for that item (matrix A19). A shape problem is an Error-class
/// <see cref="TokenErrorKind.TypeMismatch"/>; a member the type does not define is the <see cref="TokenErrorKind.InvalidMember"/>
/// Violation and the value is still used (spec 9.2).
/// </summary>
public sealed class CompositeAccessorTests
{
    private const string Red = """{"colorSpace": "srgb", "components": [1, 0, 0]}""";
    private const string Px1 = """{"value": 1, "unit": "px"}""";

    private static readonly TokenColor RedColor = new(TokenColorSpace.Srgb, 1, 0, 0);
    private static readonly TokenDimension OnePx = new(1, TokenDimensionUnit.Px);
    private static readonly TokenDimension TwoPx = new(2, TokenDimensionUnit.Px);

    private static readonly string Json = $$$"""
        {"c": {"$type": "color", "$value": {{{Red}}}}, "w": {"$type": "dimension", "$value": {"value": 2, "unit": "px"}},
         "ms": {"$type": "duration", "$value": {"value": 200, "unit": "ms"}}, "ease": {"$type": "cubicBezier", "$value": [0.5, 0, 1, 1]},
         "font": {"$type": "fontFamily", "$value": "Inter"}, "bold": {"$type": "fontWeight", "$value": "bold"},
         "dashed": {"$type": "strokeStyle", "$value": "dashed"},
         "pattern": {"$type": "strokeStyle", "$value": {"dashArray": ["{w}", {{{Px1}}}], "lineCap": "round"}},
         "border": {"$type": "border", "$value": {"color": "{c}", "width": "{w}", "style": "{dashed}"}},
         "literal": {"$type": "border", "$value": {"color": {{{Red}}}, "width": {{{Px1}}}, "style": "solid"}},
         "styled": {"$type": "border", "$value": {"color": {"$ref": "#/c/$value"}, "width": {{{Px1}}}, "style": "{pattern}"}},
         "move": {"$type": "transition", "$value": {"duration": "{ms}", "delay": {"value": 0, "unit": "ms"}, "timingFunction": "{ease}"}},
         "drop": {"$type": "shadow", "$value": {"color": "{c}", "offsetX": {{{Px1}}}, "offsetY": {{{Px1}}}, "blur": "{w}", "spread": {{{Px1}}}}},
         "inner": {"$type": "shadow", "$value": [{"color": {{{Red}}}, "offsetX": {{{Px1}}}, "offsetY": {{{Px1}}}, "blur": {{{Px1}}}, "spread": {{{Px1}}}, "inset": true}]},
         "layered": {"$type": "shadow", "$value": ["{drop}", "{inner}", {"color": "{c}", "offsetX": "{w}", "offsetY": {{{Px1}}}, "blur": {{{Px1}}}, "spread": {{{Px1}}}}]},
         "fade": {"$type": "gradient", "$value": [{"color": "{c}", "position": 0}, {"color": {{{Red}}}, "position": 42}]},
         "body": {"$type": "typography", "$value": {"fontFamily": "{font}", "fontSize": "{w}", "fontWeight": "{bold}", "letterSpacing": {{{Px1}}}, "lineHeight": 1.5}},
         "alias": {"$value": "{border}"}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void Every_composite_resolves_with_its_sub_value_aliases_and_refs_substituted()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetStrokeStyle("dashed").Keyword.ShouldBe(TokenStrokeStyleKeyword.Dashed);
        Tokens.GetStrokeStyle("pattern").ShouldBe(new TokenStrokeStyle([TwoPx, OnePx], TokenLineCap.Round));
        Tokens.GetBorder("border").ShouldBe(new TokenBorder(RedColor, TwoPx, new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed)));
        Tokens.GetBorder("literal").ShouldBe(new TokenBorder(RedColor, OnePx, new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid)));
        Tokens.GetBorder("styled").Style.ShouldBe(new TokenStrokeStyle([TwoPx, OnePx], TokenLineCap.Round));
        Tokens.GetTransition("move").ShouldBe(new TokenTransition(
            new TokenDuration(200, TokenDurationUnit.Milliseconds), new TokenDuration(0, TokenDurationUnit.Milliseconds), new TokenCubicBezier(0.5, 0, 1, 1)));
        Tokens.GetShadow("drop").ShouldBe(new TokenShadow(new TokenShadowItem(RedColor, OnePx, OnePx, TwoPx, OnePx)));
        Tokens.GetShadow("inner").Shadows.Single().Inset.ShouldBeTrue();
        Tokens.GetGradient("fade").ShouldBe(new TokenGradient(new TokenGradientStop(RedColor, 0), new TokenGradientStop(RedColor, 1)));
        Tokens.GetTypography("body").ShouldBe(new TokenTypography(new TokenFontFamily("Inter"), TwoPx, new TokenFontWeight(700, "bold"), OnePx, 1.5));
        Tokens.GetBorder("alias").ShouldBe(Tokens.GetBorder("border"));
        Info(Tokens, "border").Kind.ShouldBe(TokenValueKind.Border);
        Tokens.GetRaw("border").GetRawText().ShouldBe("""{"color": "{c}", "width": "{w}", "style": "{dashed}"}""");
    }

    // Matrix A19 (spec Example 57): an element aliasing a one-item array, or a single object, stands for that item.
    [Fact]
    public void A_shadow_element_alias_stands_for_its_target_s_one_item()
    {
        var layered = Tokens.GetShadow("layered").Shadows;

        layered.Count.ShouldBe(3);
        layered[0].ShouldBe(Tokens.GetShadow("drop").Shadows[0]);
        layered[1].Inset.ShouldBeTrue();
        layered[2].OffsetX.ShouldBe(TwoPx);
    }

    [Fact]
    public void Reads_by_TokenPath_and_TryGet_forms_agree()
    {
        TokenPath.TryParse("body", out var body).ShouldBeTrue();
        Tokens.GetTypography(body).LineHeight.ShouldBe(1.5);
        Tokens.TryGetTypography("body", out var typography).ShouldBeTrue();
        typography.FontSize.ShouldBe(TwoPx);
        Tokens.TryGetStrokeStyle("dashed", out _).ShouldBeTrue();
        Tokens.TryGetBorder("border", out _).ShouldBeTrue();
        Tokens.TryGetTransition("move", out _).ShouldBeTrue();
        Tokens.TryGetShadow("drop", out _).ShouldBeTrue();
        Tokens.TryGetGradient("fade", out _).ShouldBeTrue();
        Tokens.TryGetBorder("c", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetShadow("border")).Message.ShouldContain("'border', not 'shadow'", Case.Sensitive);
        Should.Throw<KeyNotFoundException>(() => Tokens.GetGradient("nope"));
    }

    // Matrix A19: an element aliasing a token that holds several items is a TypeMismatch on that element (9.1 forbids
    // flattening); a sub-value alias to a token of another type is a TypeMismatch; so is a missing member (9.4).
    [Theory]
    [InlineData("""{"$type": "shadow", "$value": ["{inner2}"]}""")]
    [InlineData("""{"$type": "border", "$value": {"color": "{c}", "width": "{n}", "style": "solid"}}""")]
    [InlineData("""{"$type": "border", "$value": {"color": "{c}", "width": "{c}", "style": "solid"}}""")]
    [InlineData("""{"$type": "border", "$value": {"color": "{c}", "style": "solid"}}""")]
    [InlineData("""{"$type": "gradient", "$value": [{"$ref": "#/c/$value"}]}""")]
    [InlineData("""{"$type": "strokeStyle", "$value": {"dashArray": [{"$ref": "#/n/$value"}], "lineCap": "round"}}""")]
    public void A_composite_that_does_not_fit_is_a_TypeMismatch_error(string token)
    {
        var json = "{\"c\": {\"$type\": \"color\", \"$value\": " + Red + "}, \"n\": {\"$type\": \"number\", \"$value\": 1.5},"
            + " \"one\": {\"$type\": \"shadow\", \"$value\": {\"color\": \"{c}\", \"offsetX\": " + Px1 + ", \"offsetY\": " + Px1 + ", \"blur\": " + Px1 + ", \"spread\": " + Px1 + "}},"
            + " \"inner2\": {\"$type\": \"shadow\", \"$value\": [\"{one}\", \"{one}\"]}, \"t\": " + token + "}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t")], $"{token}, strict: {strict}");
        }
    }

    // Spec 9.2: an extra sub-value is a Violation reported as InvalidMember; the value is still used.
    [Fact]
    public void An_extra_member_is_an_InvalidMember_Violation_and_the_value_is_used()
    {
        var json = "{\"t\": {\"$type\": \"border\", \"$value\": {\"color\": " + Red + ", \"width\": " + Px1 + ", \"style\": \"solid\", \"glow\": 1}}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.InvalidMember, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")]);
            set.GetBorder("t").Width.ShouldBe(OnePx);
        }
    }

    // Matrix A27 carried into composites (T10.10.1): a sub-value in the pre-2025.10 string form is read, warned.
    [Fact]
    public void A_sub_value_in_the_older_string_form_is_read_with_a_warning()
    {
        var value = "{\"color\": \"#ff0000\", \"width\": " + Px1 + ", \"style\": \"solid\"}";
        var set = Set("{\"t\": {\"$type\": \"border\", \"$value\": " + value + "}}");

        set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, TokenErrorSeverity.Warning, (string?)"t")]);
        set.Errors[0].Message.ShouldContain("before the 2025.10 format", Case.Sensitive);
        set.GetRaw("t").GetRawText().ShouldBe(value);
        set.GetBorder("t").Color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
    }

    [Fact]
    public void A_composite_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("{\"t\": {\"$type\": \"border\", \"$value\": {\"color\": " + Red + ", \"width\": " + Px1 + ", \"style\": \"solid\"}}}");
        set.AddLayer(TokenDocument.Load("{\"t\": {\"$type\": \"border\", \"$value\": {\"color\": " + Red + ", \"style\": \"solid\"}}}"));

        set.GetBorder("t").Width.ShouldBe(OnePx);
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.TypeMismatch, (int?)1)]);
    }

    // T10.4.3, spec 6.7.4: a value that contains itself once its references are substituted is circular, at every token
    // whose value holds part of the loop; a token pointing into it depends on it.
    [Theory]
    [InlineData("""{"h": {"$type": "shadow", "$value": [{"$ref": "#/h/$value"}]}}""", new[] { "h" })]
    [InlineData("""{"s": {"$type": "shadow", "$value": ["{t}"]}, "t": {"$type": "shadow", "$value": ["{s}"]}}""", new[] { "s", "t" })]
    [InlineData("""{"b": {"$type": "border", "$value": {"color": {"$ref": "#/b/$value"}, "width": {"value": 1, "unit": "px"}, "style": "solid"}}}""", new[] { "b" })]
    public void A_value_that_contains_itself_is_circular_at_every_token_holding_it(string json, string[] holders)
    {
        var set = Support.Guard.Within(Support.Guard.HangSeconds, () => Set(json));

        set.Errors.Select(e => (e.Kind, e.Path)).OrderBy(e => e.Path).ShouldBe(holders.Select(h => (TokenErrorKind.CircularAlias, (string?)h)));
        foreach (var holder in holders)
        {
            set.TryGetRaw(holder, out _).ShouldBeFalse();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.3: <c>color</c> tokens read through <see cref="TokenSet"/> as <see cref="TokenColor"/> (spec 8.1, Color Module 4):
/// every listed color space parsed and exposed, <c>none</c> components, alpha and the hex fallback; a <c>{"$ref"}</c> into a
/// component or for the whole <c>components</c> array (spec Examples 35 and 36) substituted. A shape problem is an
/// Error-class <see cref="TokenErrorKind.TypeMismatch"/>; a color space the Color Module does not list is the Violation
/// <see cref="TokenErrorKind.UnknownColorSpace"/> (token kept raw), and a bad hex fallback the Violation
/// <see cref="TokenErrorKind.InvalidColorHex"/> (the color is used with no hex).
/// </summary>
public sealed class ColorAccessorTests
{
    private const string Json = """
        {"color": {"$type": "color",
          "red": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0], "alpha": 0.5, "hex": "#FF0000"}},
          "p3": {"$value": {"colorSpace": "display-p3", "components": [0.2, 0.4, 0.6]}},
          "hue": {"$value": {"colorSpace": "oklch", "components": [0.7, 0.1, "none"]}},
          "alias": {"$value": "{color.red}"}, "pointer": {"$ref": "#/color/p3"},
          "component": {"$value": {"colorSpace": "srgb", "components": [{"$ref": "#/color/p3/$value/components/1"}, 0, {"$ref": "#/n/$value"}]}},
          "components": {"$value": {"colorSpace": "display-p3", "components": {"$ref": "#/color/p3/$value/components"}}},
          "nested": {"$value": {"colorSpace": "srgb", "components": {"$ref": "#/color/component/$value/components"}}}},
         "n": {"$type": "number", "$value": 0.25}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void Colors_in_every_space_and_their_aliases_resolve()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetColor("color.red").ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0, 0.5, "#FF0000"));
        Tokens.GetColor("color.p3").ShouldBe(new TokenColor(TokenColorSpace.DisplayP3, 0.2, 0.4, 0.6));
        var hue = Tokens.GetColor("color.hue");
        hue.ColorSpace.ShouldBe(TokenColorSpace.Oklch);
        hue.Component2.ShouldBeNull();
        Tokens.GetColor("color.alias").ShouldBe(Tokens.GetColor("color.red"));
        Tokens.GetColor("color.pointer").ShouldBe(Tokens.GetColor("color.p3"));
        Tokens.GetColor(P("color.red")).Hex.ShouldBe("#FF0000");
        Tokens.TryGetColor("color.p3", out var p3).ShouldBeTrue();
        p3.Component1.ShouldBe(0.4);
        Tokens.TryGetColor(P("color.p3"), out _).ShouldBeTrue();
        Info(Tokens, "color.red").Kind.ShouldBe(TokenValueKind.Color);
    }

    // Spec 7.3, Examples 35 and 36: a pointer to one component or to the whole components array stands for it, here or
    // through another token's substituted value.
    [Fact]
    public void A_ref_into_a_component_or_for_the_components_is_substituted()
    {
        Tokens.GetColor("color.component").ShouldBe(new TokenColor(TokenColorSpace.Srgb, 0.4, 0, 0.25));
        Tokens.GetColor("color.components").ShouldBe(new TokenColor(TokenColorSpace.DisplayP3, 0.2, 0.4, 0.6));
        Tokens.GetColor("color.nested").ShouldBe(new TokenColor(TokenColorSpace.Srgb, 0.4, 0, 0.25));
        Tokens.GetRaw("color.components").GetRawText().ShouldBe("""{"colorSpace": "display-p3", "components": {"$ref": "#/color/p3/$value/components"}}""");
    }

    // Color Module 4.2: chroma is unbounded above (lch's 230 is only a practical limit); 4.1.1.1: none is allowed in any
    // component, lightness included.
    [Theory]
    [InlineData("{\"colorSpace\": \"lch\", \"components\": [50, 231, 0]}", TokenColorSpace.Lch, 50d, 231d, 0d)]
    [InlineData("{\"colorSpace\": \"oklch\", \"components\": [\"none\", 0.1, 120]}", TokenColorSpace.Oklch, null, 0.1, 120d)]
    public void Unbounded_chroma_and_a_none_lightness_parse(string value, TokenColorSpace space, double? c0, double? c1, double? c2)
    {
        var set = Set("{\"t\": {\"$type\": \"color\", \"$value\": " + value + "}}");

        set.Errors.ShouldBeEmpty();
        set.GetColor("t").ShouldBe(new TokenColor(space, c0, c1, c2));
    }

    [Fact]
    public void A_missing_path_is_KeyNotFound_and_another_type_is_InvalidOperation()
    {
        Should.Throw<KeyNotFoundException>(() => Tokens.GetColor("color.missing"));
        Tokens.TryGetColor("color.missing", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetColor("n")).Message.ShouldContain("'number'", Case.Sensitive);
        Tokens.TryGetColor("n", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDouble("color.red")).Message.ShouldContain("'color'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => Tokens.GetColor((string)null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetColor((string)null!, out _));
    }

    // Color Module 4.1, 4.2: colorSpace and components are required, three components each a number in its space's
    // range or "none", alpha a number in [0, 1].
    [Theory]
    [InlineData("{\"components\": [1, 0, 0]}")]
    [InlineData("{\"colorSpace\": \"srgb\"}")]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [1, 0]}")]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [1.5, 0, 0]}")]
    [InlineData("{\"colorSpace\": \"hsl\", \"components\": [360, 50, 50]}")]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [1, 0, \"None\"]}")]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0], \"alpha\": 2}")]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [\"{n}\", 0, 0]}")]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/arr/$value\"}, 0, 0]}")]
    [InlineData("\"red\"")]
    [InlineData("[1, 0, 0]")]
    public void A_value_that_is_not_a_color_is_a_TypeMismatch_error(string value)
    {
        var json = "{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"arr\": {\"$type\": \"cubicBezier\", \"$value\": [0, 0, 1, 1]}, \"t\": {\"$type\": \"color\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t")], $"{value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("spec 8.1", Case.Sensitive);
            set.TryGetColor("t", out _).ShouldBeFalse();
        }
    }

    // Decided (coordinator ruling): a color space the Color Module does not list is a Violation and the token stays raw;
    // later versions may add spaces (Color Module 4.3). Compared case-sensitively.
    [Theory]
    [InlineData("cmyk")]
    [InlineData("SRGB")]
    public void An_unknown_color_space_is_an_UnknownColorSpace_Violation_and_the_token_stays_raw(string space)
    {
        var value = "{\"colorSpace\": \"" + space + "\", \"components\": [0, 0, 0, 1]}";
        var json = "{\"t\": {\"$type\": \"color\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.UnknownColorSpace, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")], $"strict: {strict}");
            set.Errors[0].Message.ShouldNotContain(space, Case.Sensitive);
            set.GetRaw("t").GetRawText().ShouldBe(value);
            set.TryGetColor("t", out _).ShouldBeFalse();
            Should.Throw<InvalidOperationException>(() => set.GetColor("t")).Message.ShouldContain("UnknownColorSpace", Case.Sensitive);
        }
    }

    // Decided: AmberIndex never uses the hex fallback, so a bad one is a Violation and the color is used with no hex.
    [Theory]
    [InlineData("\"#F00\"")]
    [InlineData("\"#ff000080\"")]
    [InlineData("16711680")]
    public void A_bad_hex_fallback_is_an_InvalidColorHex_Violation_and_the_color_is_used(string hex)
    {
        var json = "{\"t\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0], \"hex\": " + hex + "}}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.InvalidColorHex, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")], $"strict: {strict}");
            set.GetColor("t").ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
            Info(set, "t").IsInError.ShouldBe(strict);
        }
    }

    [Fact]
    public void A_color_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 1, 0]}}}""");
        set.AddLayer(TokenDocument.Load("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 2, 0]}}}"""));

        set.GetColor("c").Component1.ShouldBe(1);
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.TypeMismatch, (int?)1)]);
    }

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue();
        return path;
    }
}

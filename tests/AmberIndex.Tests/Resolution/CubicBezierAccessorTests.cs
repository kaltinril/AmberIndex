using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.9: <c>cubicBezier</c> tokens read through <see cref="TokenSet"/> as <see cref="TokenCubicBezier"/> (spec 8.6): an
/// array of four numbers, the x coordinates (first and third) in [0, 1] and the y coordinates any number. Anything else is
/// an Error-class <see cref="TokenErrorKind.TypeMismatch"/>.
/// </summary>
public sealed class CubicBezierAccessorTests
{
    private const string Json = """
        {"easing": {"$type": "cubicBezier", "standard": {"$value": [0.2, 0, 0, 1]}, "overshoot": {"$value": [0.5, -0.5, 0.5, 1.5]},
          "alias": {"$value": "{easing.standard}"}, "pointer": {"$ref": "#/easing/overshoot"},
          "ref": {"$value": [{"$ref": "#/n/$value"}, 0, {"$ref": "#/easing/standard/$value/0"}, 1]}},
         "n": {"$type": "number", "$value": 0.42}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void Four_numbers_and_their_aliases_resolve()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetCubicBezier("easing.standard").ShouldBe(new TokenCubicBezier(0.2, 0, 0, 1));
        Tokens.GetCubicBezier("easing.overshoot").ShouldBe(new TokenCubicBezier(0.5, -0.5, 0.5, 1.5));
        Tokens.GetCubicBezier("easing.alias").ShouldBe(new TokenCubicBezier(0.2, 0, 0, 1));
        Tokens.GetCubicBezier("easing.pointer").Y2.ShouldBe(1.5);
        Tokens.GetCubicBezier("easing.ref").ShouldBe(new TokenCubicBezier(0.42, 0, 0.2, 1));
        Tokens.GetCubicBezier(P("easing.standard")).X1.ShouldBe(0.2);
        Tokens.TryGetCubicBezier("easing.standard", out var standard).ShouldBeTrue();
        standard.Y2.ShouldBe(1);
        Tokens.TryGetCubicBezier(P("easing.standard"), out _).ShouldBeTrue();
        Info(Tokens, "easing.standard").Kind.ShouldBe(TokenValueKind.CubicBezier);
        Tokens.GetRaw("easing.ref").GetRawText().ShouldBe("""[{"$ref": "#/n/$value"}, 0, {"$ref": "#/easing/standard/$value/0"}, 1]""");
    }

    [Fact]
    public void A_missing_path_is_KeyNotFound_and_another_type_is_InvalidOperation()
    {
        Should.Throw<KeyNotFoundException>(() => Tokens.GetCubicBezier("easing.missing"));
        Tokens.TryGetCubicBezier("easing.missing", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetCubicBezier("n")).Message.ShouldContain("'number'", Case.Sensitive);
        Tokens.TryGetCubicBezier("n", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDuration("easing.standard")).Message.ShouldContain("'cubicBezier'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => Tokens.GetCubicBezier((string)null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetCubicBezier((string)null!, out _));
    }

    // Spec 8.6: four numbers, x in [0, 1].
    [Theory]
    [InlineData("[1.1, 0, 0, 1]")]
    [InlineData("[0, 0, -0.1, 1]")]
    [InlineData("[0, 0, 1]")]
    [InlineData("[0, 0, 1, 1, 0]")]
    [InlineData("[0, \"0\", 1, 1]")]
    [InlineData("[0, \"{n}\", 1, 1]")]
    [InlineData("{\"x1\": 0}")]
    [InlineData("\"ease-in\"")]
    public void A_value_that_is_not_a_cubic_bezier_is_a_TypeMismatch_error(string value)
    {
        var json = "{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$type\": \"cubicBezier\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t")], $"{value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("spec 8.6", Case.Sensitive);
            set.TryGetCubicBezier("t", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void A_cubic_bezier_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"e": {"$type": "cubicBezier", "$value": [0.25, 0.1, 0.25, 1]}}""");
        set.AddLayer(TokenDocument.Load("""{"e": {"$type": "cubicBezier", "$value": [2, 0.1, 0.25, 1]}}"""));

        set.GetCubicBezier("e").X1.ShouldBe(0.25);
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.TypeMismatch, (int?)1)]);
    }

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue();
        return path;
    }
}

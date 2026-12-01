using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.7: <c>fontWeight</c> tokens read through <see cref="TokenSet"/> as <see cref="TokenFontWeight"/> (spec 8.4): a
/// number from 1 to 1000, or a name from the spec's table, which keeps its name and maps to its number. An out-of-range
/// number or a name not in the table "MUST be rejected" (8.4): an Error-class <see cref="TokenErrorKind.TypeMismatch"/>,
/// where Phase 02's cheap check made an unknown name a Violation.
/// </summary>
public sealed class FontWeightAccessorTests
{
    private const string Json = """
        {"weight": {"$type": "fontWeight", "body": {"$value": 400}, "thin": {"$value": 1}, "max": {"$value": 1000}, "half": {"$value": 450.5},
          "bold": {"$value": "bold"}, "alias": {"$value": "{weight.bold}"}, "pointer": {"$ref": "#/weight/body"}},
         "n": {"$type": "number", "$value": 2}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void Numbers_and_names_and_their_aliases_resolve()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetFontWeight("weight.body").ShouldBe(new TokenFontWeight(400));
        Tokens.GetFontWeight("weight.thin").Value.ShouldBe(1);
        Tokens.GetFontWeight("weight.max").Value.ShouldBe(1000);
        Tokens.GetFontWeight("weight.half").Value.ShouldBe(450.5);
        var bold = Tokens.GetFontWeight("weight.bold");
        bold.Value.ShouldBe(700);
        bold.Keyword.ShouldBe("bold");
        Tokens.GetFontWeight("weight.alias").Keyword.ShouldBe("bold");
        Tokens.GetFontWeight("weight.pointer").Value.ShouldBe(400);
        Tokens.GetFontWeight(P("weight.body")).Keyword.ShouldBeNull();
        Tokens.TryGetFontWeight("weight.bold", out var tried).ShouldBeTrue();
        tried.ShouldBe(bold);
        Tokens.TryGetFontWeight(P("weight.bold"), out _).ShouldBeTrue();
        Info(Tokens, "weight.bold").Kind.ShouldBe(TokenValueKind.FontWeight);
    }

    // Spec 8.4's table: every name maps to its number, compared case-sensitively.
    [Theory]
    [InlineData("thin", 100)]
    [InlineData("hairline", 100)]
    [InlineData("extra-light", 200)]
    [InlineData("ultra-light", 200)]
    [InlineData("light", 300)]
    [InlineData("normal", 400)]
    [InlineData("regular", 400)]
    [InlineData("book", 400)]
    [InlineData("medium", 500)]
    [InlineData("semi-bold", 600)]
    [InlineData("demi-bold", 600)]
    [InlineData("bold", 700)]
    [InlineData("extra-bold", 800)]
    [InlineData("ultra-bold", 800)]
    [InlineData("black", 900)]
    [InlineData("heavy", 900)]
    [InlineData("extra-black", 950)]
    [InlineData("ultra-black", 950)]
    public void Each_name_maps_to_its_number(string name, double weight)
    {
        var set = Set("{\"w\": {\"$type\": \"fontWeight\", \"$value\": \"" + name + "\"}}");

        set.Errors.ShouldBeEmpty();
        set.GetFontWeight("w").ShouldBe(new TokenFontWeight(weight, name));
    }

    [Fact]
    public void A_missing_path_is_KeyNotFound_and_another_type_is_InvalidOperation()
    {
        Should.Throw<KeyNotFoundException>(() => Tokens.GetFontWeight("weight.missing"));
        Tokens.TryGetFontWeight("weight.missing", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetFontWeight("n")).Message.ShouldContain("'number'", Case.Sensitive);
        Tokens.TryGetFontWeight("n", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDouble("weight.body")).Message.ShouldContain("'fontWeight'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => Tokens.GetFontWeight((string)null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetFontWeight((string)null!, out _));
    }

    // Spec 8.4: out-of-range numbers and unknown names (case variants included) MUST be rejected.
    [Theory]
    [InlineData("0")]
    [InlineData("1001")]
    [InlineData("-400")]
    [InlineData("\"Bold\"")]
    [InlineData("\"bolder\"")]
    [InlineData("true")]
    [InlineData("[400]")]
    [InlineData("{\"value\": 400}")]
    public void A_value_that_is_not_a_font_weight_is_a_TypeMismatch_error(string value)
    {
        var json = "{\"t\": {\"$type\": \"fontWeight\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t")], $"{value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("spec 8.4", Case.Sensitive);
            if (value.StartsWith("\"", StringComparison.Ordinal))
            {
                set.Errors[0].Message.ShouldNotContain(value.Trim('"'), Case.Sensitive);
            }
            set.TryGetFontWeight("t", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void A_font_weight_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"w": {"$type": "fontWeight", "$value": "bold"}}""");
        set.AddLayer(TokenDocument.Load("""{"w": {"$type": "fontWeight", "$value": "Bold"}}"""));

        set.GetFontWeight("w").Keyword.ShouldBe("bold");
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.TypeMismatch, (int?)1)]);
    }

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue();
        return path;
    }
}

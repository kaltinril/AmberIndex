using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.1: <c>dimension</c> tokens read through <see cref="TokenSet"/> as <see cref="TokenDimension"/> (spec 8.2), with the
/// accessor table of the number reads: a missing path <see cref="KeyNotFoundException"/>, another type or a value that is
/// not a dimension <see cref="InvalidOperationException"/>, <c>TryGet</c> false instead. The typed check replaces Phase
/// 02's cheap check: a value-shape problem is an Error-class <see cref="TokenErrorKind.TypeMismatch"/> (project_decisions.md,
/// Phase 10 typed values), an unknown unit the Violation <see cref="TokenErrorKind.UnknownUnit"/> with the token kept raw.
/// </summary>
public sealed class DimensionAccessorTests
{
    private const string Json = """
        {"size": {"$type": "dimension", "px": {"$value": {"value": 16, "unit": "px"}}, "rem": {"$value": {"value": 1.5, "unit": "rem"}},
          "zero": {"$value": {"value": 0, "unit": "px"}}, "negative": {"$value": {"value": -2, "unit": "px"}},
          "alias": {"$value": "{size.px}"}, "chain": {"$value": "{size.alias}"}, "whole": {"$ref": "#/size/rem"}, "value": {"$ref": "#/size/rem/$value"},
          "extra": {"$value": {"value": 4, "unit": "px", "note": "kept"}}},
         "n": {"$type": "number", "$value": 4}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void Px_and_rem_dimensions_and_their_aliases_resolve()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetDimension("size.px").ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
        Tokens.GetDimension("size.rem").ShouldBe(new TokenDimension(1.5, TokenDimensionUnit.Rem));
        Tokens.GetDimension("size.zero").ShouldBe(new TokenDimension(0, TokenDimensionUnit.Px));
        Tokens.GetDimension("size.negative").ShouldBe(new TokenDimension(-2, TokenDimensionUnit.Px));
        Tokens.GetDimension("size.alias").ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
        Tokens.GetDimension("size.chain").ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
        Tokens.GetDimension("size.whole").ShouldBe(new TokenDimension(1.5, TokenDimensionUnit.Rem));
        Tokens.GetDimension("size.value").ShouldBe(new TokenDimension(1.5, TokenDimensionUnit.Rem));
        Tokens.GetDimension("size.extra").ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
        Tokens.TryGetDimension("size.rem", out var rem).ShouldBeTrue();
        rem.ShouldBe(new TokenDimension(1.5, TokenDimensionUnit.Rem));
        Tokens.GetDimension(P("size.px")).ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
        Tokens.TryGetDimension(P("size.px"), out var px).ShouldBeTrue();
        px.Unit.ShouldBe(TokenDimensionUnit.Px);
        Info(Tokens, "size.px").Kind.ShouldBe(TokenValueKind.Dimension);
        Info(Tokens, "size.alias").Kind.ShouldBe(TokenValueKind.Dimension);
    }

    // Reading a typed value never changes what the raw read returns.
    [Fact]
    public void The_raw_value_stays_as_written()
    {
        Tokens.GetRaw("size.extra").GetRawText().ShouldBe("""{"value": 4, "unit": "px", "note": "kept"}""");
        Tokens.GetRaw("size.alias").GetRawText().ShouldBe("""{"value": 16, "unit": "px"}""");
    }

    [Fact]
    public void A_missing_path_is_KeyNotFound_and_another_type_is_InvalidOperation()
    {
        Should.Throw<KeyNotFoundException>(() => Tokens.GetDimension("size.missing"));
        Should.Throw<KeyNotFoundException>(() => Tokens.GetDimension("size"));
        Tokens.TryGetDimension("size.missing", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDimension("n")).Message.ShouldContain("'number'", Case.Sensitive);
        Tokens.TryGetDimension("n", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDouble("size.px")).Message.ShouldContain("'dimension'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => Tokens.GetDimension((string)null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetDimension((string)null!, out _));
    }

    // Spec 8.2, 8.2.1: value and unit are required, the unit even for 0; value is a number. Error class in both modes, and
    // the token has no value (project_decisions.md, Phase 10 typed values).
    [Theory]
    [InlineData("{\"value\": 0}")]
    [InlineData("{\"unit\": \"px\"}")]
    [InlineData("{\"value\": \"16\", \"unit\": \"px\"}")]
    [InlineData("{\"value\": 16, \"unit\": 1}")]
    [InlineData("{\"value\": {\"not\": \"ref\"}, \"unit\": \"px\"}")]
    [InlineData("{\"value\": \"{n}\", \"unit\": \"px\"}")]
    [InlineData("16")]
    [InlineData("[16, \"px\"]")]
    public void A_value_that_is_not_a_dimension_is_a_TypeMismatch_error(string value)
    {
        var json = "{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$type\": \"dimension\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Column)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t", json.IndexOf("$value\": " + value, StringComparison.Ordinal) + 10)],
                $"{value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("spec 8.2", Case.Sensitive);
            Should.Throw<InvalidOperationException>(() => set.GetDimension("t")).Message.ShouldContain("TypeMismatch", Case.Sensitive);
            set.TryGetDimension("t", out _).ShouldBeFalse();
            Info(set, "t").IsInError.ShouldBeTrue();
        }
    }

    [Fact]
    public void A_number_with_no_finite_double_is_NumberOutOfRange()
    {
        var set = Set("""{"t": {"$type": "dimension", "$value": {"value": 1e400, "unit": "px"}}}""");

        set.Errors.Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.NumberOutOfRange, TokenErrorSeverity.Error)]);
        set.TryGetDimension("t", out _).ShouldBeFalse();
    }

    // Decided (coordinator ruling): a unit other than px or rem is a Violation, a warning or under Strict an error, and the
    // token keeps its raw value; a later spec may add units. Compared case-sensitively.
    [Theory]
    [InlineData("vw")]
    [InlineData("PX")]
    public void An_unknown_unit_is_an_UnknownUnit_Violation_and_the_token_stays_raw(string unit)
    {
        var value = "{\"value\": 16, \"unit\": \"" + unit + "\"}";
        var json = "{\"t\": {\"$type\": \"dimension\", \"$value\": " + value + "}, \"a\": {\"$value\": \"{t}\"}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.UnknownUnit, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")], $"strict: {strict}");
            set.Errors[0].Message.ShouldNotContain(unit, Case.Sensitive);
            set.GetRaw("t").GetRawText().ShouldBe(value);
            set.GetRaw("a").GetRawText().ShouldBe(value);
            set.TryGetDimension("t", out _).ShouldBeFalse();
            set.TryGetDimension("a", out _).ShouldBeFalse();
            Should.Throw<InvalidOperationException>(() => set.GetDimension("t")).Message.ShouldContain("UnknownUnit", Case.Sensitive);
            Info(set, "t").Kind.ShouldBe(TokenValueKind.Raw);
        }
    }

    // Spec 7.3: a {"$ref"} inside the value stands for the value it points at, here or in another token's value.
    [Fact]
    public void A_ref_inside_the_value_is_substituted()
    {
        var set = Set("""
            {"n": {"$type": "number", "$value": 4}, "u": {"$type": "dimension", "$value": {"value": 1, "unit": "rem"}},
             "t": {"$type": "dimension", "$value": {"value": {"$ref": "#/n/$value"}, "unit": {"$ref": "#/u/$value/unit"}}},
             "b": {"$type": "border", "$value": {"color": {"colorSpace": "srgb", "components": [0, 0, 0]}, "width": {"value": {"$ref": "#/n/$value"}, "unit": "px"}, "style": "solid"}},
             "w": {"$type": "dimension", "$ref": "#/b/$value/width"}}
            """);

        set.Errors.ShouldBeEmpty();
        set.GetDimension("t").ShouldBe(new TokenDimension(4, TokenDimensionUnit.Rem));
        set.GetDimension("w").ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
        set.GetRaw("t").GetRawText().ShouldBe("""{"value": {"$ref": "#/n/$value"}, "unit": {"$ref": "#/u/$value/unit"}}""");
    }

    // A {"$ref"} inside the value that points at nothing leaves the token without a value, reported at the token; one that
    // points at a value of the wrong kind is a TypeMismatch.
    [Fact]
    public void A_ref_inside_the_value_that_fails_is_reported_at_the_token()
    {
        const string Json = """
            {"s": {"$type": "number", "$value": "x"}, "o": {"$value": {"colorSpace": "srgb", "components": [0, 0, 0]}, "$type": "color"},
             "missing": {"$type": "dimension", "$value": {"value": {"$ref": "#/nope/$value"}, "unit": "px"}},
             "broken": {"$type": "dimension", "$value": {"value": {"$ref": "#/s/$value"}, "unit": "px"}},
             "object": {"$type": "dimension", "$value": {"value": {"$ref": "#/o/$value"}, "unit": "px"}}}
            """;

        var set = Set(Json);

        set.Errors.Where(e => e.Path != "s").Select(e => (e.Kind, e.Path)).ShouldBe(
        [
            (TokenErrorKind.MissingPointerTarget, (string?)"missing"),
            (TokenErrorKind.TypeMismatch, "broken"),
            (TokenErrorKind.TypeMismatch, "object"),
        ]);
        set.TryGetDimension("missing", out _).ShouldBeFalse();
        set.TryGetDimension("broken", out _).ShouldBeFalse();
        set.TryGetDimension("object", out _).ShouldBeFalse();
    }

    // Object model section 6: a dimension a later layer breaks keeps its last good value, and so does its alias.
    [Fact]
    public void A_dimension_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"$type": "dimension", "a": {"$value": {"value": 8, "unit": "px"}}, "b": {"$value": "{a}"}}""");
        set.AddLayer(TokenDocument.Load("""{"a": {"$value": {"value": 8}}}"""));

        set.GetDimension("a").ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        set.GetDimension("b").ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        set.TryGetDimension("a", out var a).ShouldBeTrue();
        a.Value.ShouldBe(8);
        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.DependsOnBrokenToken, (string?)"b"), (TokenErrorKind.TypeMismatch, "a")]);
    }

    [Fact]
    public void A_hit_does_not_allocate()
    {
#if NET
        var path = P("size.rem");
        var total = 0d;

        var allocated = Support.Allocation.Least(() =>
        {
            total = 0d;
            for (var i = 0; i < 1000; i++)
            {
                total += Read(path);
            }
        });

        allocated.ShouldBe(0L);
        total.ShouldBe(1000 * 3);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    private static double Read(TokenPath path) =>
        Tokens.GetDimension("size.rem").Value + (Tokens.TryGetDimension(path, out var value) ? value.Value : 0);

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue();
        return path;
    }
}

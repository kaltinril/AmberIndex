using System;
using System.Linq;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Value resolution and type validation (T02.7.1, T02.7.2): a <c>number</c> resolves to a <see cref="double"/> with the
/// internal parser on every target (D-08; matrix A30), a <c>number</c> token whose value is not a number is a type
/// mismatch (spec 8, 8.7), a <c>$value</c> of <c>null</c> fits no type (matrix A22), and every other type, official or not,
/// stays raw JSON equal to its source text (D-04).
/// </summary>
public sealed class ValueResolutionTests
{
    [Theory]
    [InlineData("0", 0d)]
    [InlineData("1e3", 1000d)]
    [InlineData("1.50", 1.5d)]
    [InlineData("1e-7", 1e-7)]
    [InlineData("1.7976931348623157e308", double.MaxValue)]
    [InlineData("123456789012345678901234567890", 1.2345678901234568E+29)]
    [InlineData("-42.25", -42.25)]
    public void Spec_8_7_NumberValuesResolve(string lexeme, double expected)
    {
        var token = Get("{\"n\": {\"$type\": \"number\", \"$value\": " + lexeme + "}}", "n", out var resolved);

        resolved.Errors.ShouldBeEmpty();
        token.Kind.ShouldBe(TokenValueKind.Number);
        token.Number.ShouldBe(expected);
        token.Value!.Value.GetRawText().ShouldBe(lexeme);
    }

    // Matrix A30: -0 keeps its sign, on every target.
    [Fact]
    public void Negative_zero_keeps_its_sign()
    {
        var token = Get("{\"n\": {\"$type\": \"number\", \"$value\": -0}}", "n", out _);

        BitConverter.DoubleToInt64Bits(token.Number).ShouldBe(BitConverter.DoubleToInt64Bits(-0d));
    }

    // Matrix A30: a lexeme with no finite double is an error, never infinity; the text is kept.
    [Fact]
    public void A_number_beyond_double_is_NumberOutOfRange()
    {
        const string Json = "{\"n\": {\"$type\": \"number\", \"$value\": 1e400}}";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Column))
            .ShouldBe([(TokenErrorKind.NumberOutOfRange, TokenErrorSeverity.Error, (string?)"n", Json.IndexOf("1e400", StringComparison.Ordinal) + 1)]);
        Broken(resolved, "n");
    }

    [Theory]
    [InlineData("\"12\"")]
    [InlineData("{\"value\": 1}")]
    [InlineData("[1]")]
    [InlineData("true")]
    public void Spec_8_7_NumberWithStringValueIsReported_and_8_NumberTokenWithObjectValueIsReported(string value)
    {
        var json = "{\"n\": {\"$type\": \"number\", \"$value\": " + value + "}}";

        var resolved = TypeDeterminationTests.Resolve(json);

        resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Column))
            .ShouldBe([(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"n", json.IndexOf(value, StringComparison.Ordinal) + 1)]);
        Broken(resolved, "n");
    }

    // Matrix A22: no official type allows null, so it is reported for each, in both modes.
    [Theory]
    [InlineData("number")]
    [InlineData("color")]
    [InlineData("shadow")]
    public void Spec_8_NullValueIsReported(string type)
    {
        var json = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": null}}";

        foreach (var strict in new[] { false, true })
        {
            var resolved = TypeDeterminationTests.Resolve(json, strict);

            resolved.Errors.Where(e => e.Kind != TokenErrorKind.UnknownType).Select(e => (e.Kind, e.Severity, e.Path, e.Column))
                .ShouldBe([(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t", json.IndexOf("null", StringComparison.Ordinal) + 1)]);
            Broken(resolved, "t");
        }
    }

    // Matrix A22 covers the official types only (accepted by default, 2026-11-30, phase-02-read.md N4): a non-standard or
    // vendor type's value is kept raw whatever it is, null included, so nothing is lost.
    [Theory]
    [InlineData("boolean")]
    [InlineData("vendor.thing")]
    public void Null_on_a_non_standard_type_stays_raw(string type)
    {
        var json = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": null}}";

        foreach (var strict in new[] { false, true })
        {
            var resolved = TypeDeterminationTests.Resolve(json, strict);

            resolved.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.UnknownType]);
            resolved.TryGet("t", out var t).ShouldBeTrue();
            t.IsBroken.ShouldBeFalse();
            t.Value!.Value.GetRawText().ShouldBe("null");
        }
    }

    // D-04: every type not resolved yet stays raw, its text exactly the source bytes, escapes and all.
    [Theory]
    [InlineData("boolean", "true")]
    [InlineData("string", "\"caf\\u00e9 \\u2603\"")]
    [InlineData("vendor.thing", "[1, {\"a\": null}]")]
    public void Spec_8_RawTypedValuesRoundTrip(string type, string value)
    {
        var token = Get("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}", "t", out _);

        token.Kind.ShouldBe(TokenValueKind.Raw);
        token.Value!.Value.GetRawText().ShouldBe(value);
        token.Value!.Value.Type.ShouldBe(type);
    }

    // Spec 7.2.2: an alias reads the number at the end of its chain; one to a broken number depends on it.
    [Fact]
    public void An_alias_to_a_number_resolves_to_it_and_one_to_a_broken_number_depends_on_it()
    {
        const string Json = """{"n": {"$type": "number", "$value": 2.5}, "a": {"$value": "{n}"}, "bad": {"$type": "number", "$value": "x"}, "b": {"$value": "{bad}"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"bad"), (TokenErrorKind.DependsOnBrokenToken, "b")]);
        AliasResolutionTests.Get(resolved, "a").Number.ShouldBe(2.5);
        AliasResolutionTests.Get(resolved, "a").Kind.ShouldBe(TokenValueKind.Number);
    }

    // Spec 7.4.5 "Type mismatches": a pointer into a value that lands on something that is not a number, for a number token.
    [Fact]
    public void Spec_7_4_5_RefYieldingStringForNumberIsReported()
    {
        const string Json = """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}, "n": {"$type": "number", "$ref": "#/c/$value/colorSpace"}, "m": {"$type": "number", "$ref": "#/c/$value/components/0"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"n")]);
        AliasResolutionTests.Get(resolved, "m").Number.ShouldBe(1d);
    }

    // Spec 6.1, matrix A21: a token holding children has no value, so an alias to it depends on it.
    [Fact]
    public void A_token_with_children_has_no_value_for_its_aliases()
    {
        const string Json = """{"t": {"$type": "number", "$value": 1, "child": {"$value": 2}}, "a": {"$value": "{t}"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.DependsOnBrokenToken, (string?)"a")]);
        Broken(resolved, "t");
    }

    // Matrix A07 (1): an object with $ref and no $value is a token, so one with a child is a token holding children too.
    [Fact]
    public void A_ref_token_with_children_has_no_value_for_its_aliases()
    {
        const string Json = """{"c": {"$type": "number", "$value": 1}, "r": {"$ref": "#/c", "x": {}}, "a": {"$value": "{r}"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.DependsOnBrokenToken, (string?)"a")]);
        Broken(resolved, "r");
    }

    private static ResolvedToken Get(string json, string path, out ResolvedTokens resolved)
    {
        resolved = TypeDeterminationTests.Resolve(json);
        return AliasResolutionTests.Get(resolved, path);
    }

    private static void Broken(ResolvedTokens resolved, string path)
    {
        var token = AliasResolutionTests.Get(resolved, path);
        token.IsBroken.ShouldBeTrue(path);
        token.Value.ShouldBeNull(path);
    }
}

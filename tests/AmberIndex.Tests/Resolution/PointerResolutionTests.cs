using System;
using System.Linq;
using System.Text;
using AmberIndex.Internal.Values;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// <c>$ref</c> JSON Pointers (T02.5.1 to T02.5.3): same-document RFC 6901 pointers in place of a value (spec 7.1.2,
/// Examples 21 and 32) and inside one (spec 7.3), to a whole token or into its value, with <c>~0</c> and <c>~1</c>
/// escapes and no percent-decoding (conformance matrix A06, A07), typed by their target before their group when they name
/// a whole token (A05), resolved in the same iterative walk as curly-brace aliases.
/// </summary>
public sealed class PointerResolutionTests
{
    private const string Colors = """
        "colors": {"blue": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0.1, 0.2, 1]}}},
        "n": {"$type": "number", "$value": 3}
        """;

    [Theory]
    [InlineData("#/n/$value")]
    [InlineData("#/n")]
    public void Spec_7_1_2_RefInPlaceOfValueResolves_and_6_6_2_RefToWholeTokenResolves(string pointer)
    {
        var resolved = Resolve("{" + Colors + ", \"r\": {\"$ref\": \"" + pointer + "\"}}");

        resolved.Errors.ShouldBeEmpty();
        var r = Get(resolved, "r");
        r.ValueToken.ShouldBeSameAs(Get(resolved, "n"));
        r.Value!.Value.GetRawText().ShouldBe("3");
        r.Type.ShouldBe("number");
        r.TypeSource.ShouldBe(TypeSource.Reference);
        r.Target.ShouldBeSameAs(Get(resolved, "n"));
    }

    // A05: a whole-token pointer's target type comes before the group's.
    [Fact]
    public void Spec_5_2_2_RefTakesTargetTypeBeforeGroupType()
    {
        var resolved = Resolve("{" + Colors + ", \"g\": {\"$type\": \"dimension\", \"r\": {\"$ref\": \"#/colors/blue\"}}}");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "g.r").Type.ShouldBe("color");
        Get(resolved, "g.r").TypeSource.ShouldBe(TypeSource.Reference);
    }

    [Fact]
    public void Spec_7_3_RefInsideValueResolves()
    {
        var resolved = Resolve("{" + Colors + """, "t": {"$value": {"$ref": "#/n/$value"}}}""");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "t").ValueToken.ShouldBeSameAs(Get(resolved, "n"));
        Get(resolved, "t").Type.ShouldBe("number");
    }

    // Spec 7.3: a pointer into a value yields that location; it supplies no type, so the token types itself.
    [Fact]
    public void Spec_7_1_2_RefToColorComponentYieldsNumber()
    {
        var resolved = Resolve("{" + Colors + """, "r": {"$type": "number", "$ref": "#/colors/blue/$value/components/2"}, "g": {"$type": "number", "s": {"$ref": "#/colors/blue/$value/components/0"}}}""");

        resolved.Errors.ShouldBeEmpty();
        var r = Get(resolved, "r");
        r.ValueToken.ShouldBeSameAs(Get(resolved, "colors.blue"));
        r.Value!.Value.GetRawText().ShouldBe("1");
        r.Value!.Value.Kind.ShouldBe(RawValueKind.Number);
        r.Value!.Value.Type.ShouldBe("number");
        r.TypeSource.ShouldBe(TypeSource.Explicit);
        Get(resolved, "g.s").Value!.Value.GetRawText().ShouldBe("0.1");
        Get(resolved, "g.s").TypeSource.ShouldBe(TypeSource.Group);
    }

    [Fact]
    public void A_pointer_into_a_value_gives_no_type_of_its_own()
    {
        var resolved = Resolve("{" + Colors + """, "r": {"$ref": "#/colors/blue/$value/components/2"}}""");

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingType, (string?)"r")]);
        Get(resolved, "r").Type.ShouldBeNull();
    }

    [Fact]
    public void Spec_7_4_1_PointerEscapesResolve_and_PointerWithSpaceResolves()
    {
        var resolved = Resolve("""
            {"a/b": {"$type": "number", "$value": 1}, "c~d": {"$type": "number", "$value": 2}, "brand colors": {"primary": {"$type": "number", "$value": 3}},
             "x": {"$ref": "#/a~1b/$value"}, "y": {"$ref": "#/c~0d"}, "z": {"$ref": "#/brand colors/primary/$value"}, "w": {"$ref": "#/c~01"}}
            """);

        Get(resolved, "x").Value!.Value.GetRawText().ShouldBe("1");
        Get(resolved, "y").Value!.Value.GetRawText().ShouldBe("2");
        Get(resolved, "z").Value!.Value.GetRawText().ShouldBe("3");
        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingPointerTarget, (string?)"w")]);
    }

    [Fact]
    public void Spec_7_4_1_PointerArrayIndexResolves()
    {
        var resolved = Resolve("""{"ease": {"$type": "cubicBezier", "$value": [0.5, 0, 1, 1]}, "x2": {"$type": "number", "$ref": "#/ease/$value/2"}}""");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "x2").Value!.Value.GetRawText().ShouldBe("1");
    }

    [Fact]
    public void Spec_7_5_1_PointerAndAliasToSameValueAgree()
    {
        var resolved = Resolve("{" + Colors + """, "a": {"$value": "{n}"}, "b": {"$ref": "#/n/$value"}, "c": {"$ref": "#/n"}}""");

        resolved.Errors.ShouldBeEmpty();
        foreach (var path in new[] { "a", "b", "c" })
        {
            Get(resolved, path).ValueToken.ShouldBeSameAs(Get(resolved, "n"), path);
            Get(resolved, path).Value!.Value.ShouldBe(Get(resolved, "n").Value!.Value, path);
        }
    }

    // Spec 7.2.2: references are followed to an explicit value, whichever syntax each step uses.
    [Fact]
    public void Pointer_and_alias_chains_mix()
    {
        var resolved = Resolve("{" + Colors + """, "a": {"$ref": "#/b"}, "b": {"$value": "{c}"}, "c": {"$value": {"$ref": "#/n/$value"}}}""");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "a").ValueToken.ShouldBeSameAs(Get(resolved, "n"));
        Get(resolved, "a").Type.ShouldBe("number");
    }

    // Spec 7.3: a pointer into a value follows the references it meets on the way: the token it names may be an alias, a
    // $ref object may sit inside the value, and a composite's sub-value may be an alias (matrix A18).
    [Fact]
    public void A_pointer_into_a_value_follows_references_on_the_way()
    {
        var resolved = Resolve("""
            {"n": {"$type": "number", "$value": 0.5},
             "red": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [{"$ref": "#/n/$value"}, 0, 0]}},
             "alias": {"$value": "{red}"},
             "px": {"$type": "dimension", "$value": {"value": 2, "unit": "px"}},
             "sh": {"$type": "shadow", "$value": {"color": "{alias}", "offsetX": "{px}", "offsetY": "{px}", "blur": "{px}", "spread": "{px}"}},
             "a": {"$type": "number", "$ref": "#/alias/$value/components/0"},
             "b": {"$type": "number", "$ref": "#/sh/$value/color/components/0"},
             "c": {"$type": "number", "$ref": "#/sh/$value/offsetX/value"}}
            """);

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "a").ValueToken.ShouldBeSameAs(Get(resolved, "n"));
        Get(resolved, "a").Value!.Value.GetRawText().ShouldBe("0.5");
        Get(resolved, "b").Value!.Value.GetRawText().ShouldBe("0.5");
        Get(resolved, "c").ValueToken.ShouldBeSameAs(Get(resolved, "px"));
        Get(resolved, "c").Value!.Value.GetRawText().ShouldBe("2");
    }

    // Spec 6.7.4: no recursion that grows with the input, whichever order the chain is written in.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Spec_6_7_4_LongPointerChainDoesNotOverflowStack(bool forward)
    {
        const int Steps = 10_000;
        var json = new StringBuilder("{");
        for (var i = 0; i < Steps; i++)
        {
            var index = forward ? i : Steps - 1 - i;
            json.Append("\"t").Append(index).Append(index % 2 == 0 ? "\": {\"$ref\": \"#/t" : "\": {\"$value\": {\"$ref\": \"#/t").Append(index + 1).Append(index % 2 == 0 ? "\"}, " : "/$value\"}}, ");
        }

        json.Append("\"t").Append(Steps).Append("\": {\"$value\": [0, 0, 1, 1], \"$type\": \"cubicBezier\"}}");

        // A chain of Steps links, past the default MaxAliasChainLength of 1,024, so the option is raised.
        var resolved = TokenResolver.Resolve(TokenDocument.Load(json.ToString(), new TokenLoadOptions { MaxAliasChainLength = Steps }));

        resolved.Errors.ShouldBeEmpty();
        var end = Get(resolved, "t" + Steps);
        resolved.Tokens.ShouldAllBe(t => t.ValueToken == end && t.Type == "cubicBezier");
    }

    // T02.5.3, Phase 03: a pointer is a reference like an alias, recorded with its span for rename rewriting.
    [Fact]
    public void Pointers_are_recorded_as_references_with_their_spans()
    {
        var json = "{" + Colors + """, "r": {"$ref": "#/n/$value"}, "v": {"$value": {"$ref": "#/n"}}, "px": {"$type": "dimension", "$value": {"value": 1, "unit": "px"}}, "s": {"$type": "shadow", "$value": {"color": {"$ref": "#/colors/blue/$value"}, "offsetX": "{px}", "offsetY": "{px}", "blur": "{px}", "spread": "{px}"}}}""";

        var resolved = Resolve(json);

        resolved.Errors.ShouldBeEmpty();
        Sites(resolved, "r").ShouldBe([("n", string.Empty, json.IndexOf("\"#/n/$value\"", StringComparison.Ordinal), ValueReferenceSyntax.Pointer)]);
        Sites(resolved, "v").ShouldBe([("n", string.Empty, json.IndexOf("\"#/n\"", StringComparison.Ordinal), ValueReferenceSyntax.Pointer)]);
        Sites(resolved, "s").ShouldBe(
        [
            ("colors.blue", "/color", json.IndexOf("\"#/colors/blue/$value\"", StringComparison.Ordinal), ValueReferenceSyntax.Pointer),
            ("px", "/offsetX", json.IndexOf("\"{px}\"", StringComparison.Ordinal), ValueReferenceSyntax.Curly),
            ("px", "/offsetY", json.IndexOf("\"{px}\"", json.IndexOf("\"{px}\"", StringComparison.Ordinal) + 1, StringComparison.Ordinal), ValueReferenceSyntax.Curly),
            ("px", "/blur", json.LastIndexOf("\"{px}\"", json.LastIndexOf("\"{px}\"", StringComparison.Ordinal) - 1, StringComparison.Ordinal), ValueReferenceSyntax.Curly),
            ("px", "/spread", json.LastIndexOf("\"{px}\"", StringComparison.Ordinal), ValueReferenceSyntax.Curly),
        ]);
    }

    private static (string, string, int, ValueReferenceSyntax)[] Sites(ResolvedTokens resolved, string path) =>
        Get(resolved, path).References.Select(r => (r.Target.Text, r.Pointer, r.Span.Start, r.Syntax)).ToArray();

    private static ResolvedTokens Resolve(string json) => TypeDeterminationTests.Resolve(json);

    private static ResolvedToken Get(ResolvedTokens resolved, string path) => AliasResolutionTests.Get(resolved, path);
}

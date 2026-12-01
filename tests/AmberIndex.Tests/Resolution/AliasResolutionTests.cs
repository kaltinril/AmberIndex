using System;
using System.Linq;
using System.Text;
using AmberIndex.Resolving;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Curly-brace aliases and chains (T02.4.1 to T02.4.3): an alias resolves to the <c>$value</c> of the token at the end
/// of its chain (spec 7.1.1, 7.2.2), a <c>$root</c> token is named with its <c>$root</c> segment (spec 6.2, 6.7.2), long
/// chains resolve without recursion (spec 6.7.4), and aliases inside composite values are recorded with their spans,
/// never resolved (matrix A18).
/// </summary>
public sealed class AliasResolutionTests
{
    [Fact]
    public void Spec_7_1_1_AliasResolvesToTargetValue()
    {
        var resolved = Resolve("{\"base\": {\"$value\": 1.50, \"$type\": \"number\"}, \"alias\": {\"$value\": \"{base}\"}}");

        resolved.Errors.ShouldBeEmpty();
        var alias = Get(resolved, "alias");
        alias.Target.ShouldBeSameAs(Get(resolved, "base"));
        alias.ValueToken.ShouldBeSameAs(Get(resolved, "base"));
        alias.ValueToken!.Node.RawValue!.Value.GetRawText().ShouldBe("1.50");
        Get(resolved, "base").ValueToken.ShouldBeSameAs(Get(resolved, "base"));
        alias.IsBroken.ShouldBeFalse();
    }

    [Fact]
    public void Spec_7_2_2_ThreeStepChainResolves()
    {
        var resolved = Resolve(
            "{\"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{c}\"}, \"c\": {\"$value\": \"{g.d}\"}, \"g\": {\"d\": {\"$value\": 7, \"$type\": \"number\"}}}");

        resolved.Errors.ShouldBeEmpty();
        var end = Get(resolved, "g.d");
        foreach (var path in new[] { "a", "b", "c" })
        {
            Get(resolved, path).ValueToken.ShouldBeSameAs(end, path);
            Get(resolved, path).Type.ShouldBe("number", path);
        }

        Get(resolved, "a").Target.ShouldBeSameAs(Get(resolved, "b"));
    }

    // Spec 6.2 Example 10: the root token's path keeps its $root segment.
    [Fact]
    public void Spec_6_2_AliasToRootTokenResolves()
    {
        var resolved = Resolve(
            "{\"color\": {\"accent\": {\"$type\": \"number\", \"$root\": {\"$value\": 3}, \"light\": {\"$value\": 4}}}, \"x\": {\"$value\": \"{color.accent.$root}\"}}");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "x").ValueToken.ShouldBeSameAs(Get(resolved, "color.accent.$root"));
        Get(resolved, "x").Type.ShouldBe("number");
    }

    // Spec 7.1.1: an alias names a token by its exact, case-sensitive path; one written with escapes is the same alias.
    [Fact]
    public void Escaped_alias_text_is_read_unescaped()
    {
        var resolved = Resolve("{\"a b\": {\"$value\": 1, \"$type\": \"number\"}, \"x\": {\"$value\": \"\\u007Ba b\\u007D\"}}");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "x").ValueToken.ShouldBeSameAs(Get(resolved, "a b"));
    }

    // Spec 6.7.4: cycle detection and chain following are iterative. A chain written in either order resolves, and every
    // token is visited once.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Spec_6_7_4_LongChainDoesNotOverflowStack(bool forward)
    {
        const int Steps = 10_000;
        var json = new StringBuilder("{");
        for (var i = 0; i < Steps; i++)
        {
            var index = forward ? i : Steps - 1 - i;
            json.Append("\"t").Append(index).Append("\": {\"$value\": \"{t").Append(index + 1).Append("}\"}, ");
        }

        json.Append("\"t").Append(Steps).Append("\": {\"$value\": 5, \"$type\": \"number\"}}");

        // A chain of Steps links, past the default MaxAliasChainLength of 1,024, so the option is raised.
        var resolved = TokenResolver.Resolve(TokenDocument.Load(json.ToString(), new TokenLoadOptions { MaxAliasChainLength = Steps }));

        resolved.Errors.ShouldBeEmpty();
        var end = Get(resolved, "t" + Steps);
        resolved.Tokens.ShouldAllBe(t => t.ValueToken == end && t.Type == "number");
    }

    [Fact]
    public void Long_cycle_reports_every_token_without_overflowing_the_stack()
    {
        const int Steps = 10_000;
        var json = new StringBuilder("{");
        for (var i = 0; i < Steps; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"t").Append(i).Append("\": {\"$value\": \"{t").Append((i + 1) % Steps).Append("}\"}");
        }

        var resolved = Resolve(json.Append('}').ToString());

        resolved.Errors.Count.ShouldBe(Steps);
        resolved.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.CircularAlias);
        resolved.Errors.Select(e => e.Message).Distinct().Count().ShouldBe(1);
        resolved.Tokens.ShouldAllBe(t => t.IsBroken && t.ValueToken == null);
    }

    // Spec 5.2.2: an untyped token's type is its alias target's resolved type, inside a cycle too, though no token in
    // the cycle has a value (spec 7.2.3).
    [Fact]
    public void Untyped_token_in_a_cycle_takes_the_type_of_the_next_token()
    {
        var resolved = Resolve("{\"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{c}\", \"$type\": \"number\"}, \"c\": {\"$value\": \"{a}\"}}");

        resolved.Tokens.Select(t => (t.Path, t.Type, t.TypeSource, t.IsBroken)).ShouldBe(
            [("a", "number", TypeSource.Reference, true), ("b", "number", TypeSource.Explicit, true), ("c", "number", TypeSource.Reference, true)]);
    }

    // T02.4.3: an alias inside a raw composite value is recorded with the path it names and its span, not resolved.
    [Fact]
    public void Aliases_inside_a_shadow_value_are_recorded_with_their_spans()
    {
        const string Json = "{\"brand\": {\"red\": {\"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}, \"$type\": \"color\"}, \"gap\": {\"$value\": {\"value\": 2, \"unit\": \"px\"}, \"$type\": \"dimension\"}},"
            + " \"shadow\": {\"$type\": \"shadow\", \"$value\": {\"color\": \"{brand.red}\", \"offsetX\": \"{brand.gap}\", \"offsetY\": {\"value\": 0, \"unit\": \"px\"}, \"blur\": {\"value\": 4, \"unit\": \"px\"}, \"spread\": {\"value\": 0, \"unit\": \"px\"}}}}";

        var resolved = Resolve(Json);

        resolved.Errors.ShouldBeEmpty();
        var shadow = Get(resolved, "shadow");
        shadow.ValueToken.ShouldBeSameAs(shadow);
        shadow.References.Select(r => (r.Target.Text, r.Pointer, r.Span.Start, r.Span.Length)).ShouldBe(
        [
            ("brand.red", "/color", Json.IndexOf("\"{brand.red}\"", StringComparison.Ordinal), "\"{brand.red}\"".Length),
            ("brand.gap", "/offsetX", Json.IndexOf("\"{brand.gap}\"", StringComparison.Ordinal), "\"{brand.gap}\"".Length),
        ]);
    }

    [Fact]
    public void A_whole_value_alias_is_recorded_as_a_reference()
    {
        const string Json = "{\"n\": {\"$value\": 1, \"$type\": \"number\"}, \"a\": {\"$value\": \"{n}\"}}";

        var resolved = Resolve(Json);

        Get(resolved, "a").References.Select(r => (r.Target.Text, r.Pointer, r.Span.Start, r.Span.Length))
            .ShouldBe([("n", string.Empty, Json.IndexOf("\"{n}\"", StringComparison.Ordinal), 5)]);
        Get(resolved, "n").References.ShouldBeEmpty();
    }

    // Matrix A18: only a composite's sub-values hold aliases; inside a single-value type the text is a value.
    [Fact]
    public void Spec_7_3_CurlyBraceInsideDimensionIsNotAReference()
    {
        var resolved = Resolve("{\"n\": {\"$value\": 1, \"$type\": \"number\"}, \"d\": {\"$value\": {\"value\": \"{n}\", \"unit\": \"px\"}, \"$type\": \"dimension\"}}");

        Get(resolved, "d").References.ShouldBeEmpty();
    }

    // Resolution findings use the load's positions (QA N7): 1-based lines across CRLF, UTF-16 columns, a tab is one column,
    // and a BOM is not a column.
    [Fact]
    public void Resolution_errors_are_positioned_after_a_bom_across_crlf_lines_tabs_and_non_ascii_names()
    {
        var input = Bytes.Concat(
            Bytes.Hex("EF BB BF"),
            Bytes.Utf8("{\"x\": {\"$value\": 1},\r\n\t\"é\": {\"$value\": \"{missing}\"},\r\n\t\"g\": {\r\n\t\t\"t\": {\"$value\": 1}\r\n\t}\r\n}"));

        var resolved = TokenResolver.Resolve(TokenDocument.Load(input));

        resolved.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.MissingType, (string?)"x", 1, 2),
            (TokenErrorKind.MissingAliasTarget, "é", 2, 18),
            (TokenErrorKind.MissingType, "g.t", 4, 3),
        ]);
    }

    internal static ResolvedTokens Resolve(string json, bool strict = false) => TypeDeterminationTests.Resolve(json, strict);

    internal static ResolvedToken Get(ResolvedTokens resolved, string path)
    {
        resolved.TryGet(path, out var token).ShouldBeTrue(path);
        return token;
    }
}

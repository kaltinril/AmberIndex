using System;
using System.Linq;
using AmberIndex.Resolving;
using AmberIndex.Tests.Resolution;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// The error kinds of <c>$ref</c> pointers (T02.5.1, T02.5.3): an invalid pointer, a reference to another file, a missing
/// location, a target that is not a token, <c>$ref</c> beside <c>$value</c>, and cycles through pointers alone or mixed
/// with curly-brace aliases (spec 7.1.2, 7.2.3, 7.4.5; conformance matrix A06, A07, A26), each at the referring token,
/// at its pointer string, an error in both modes.
/// </summary>
public sealed class PointerErrorKindTests
{
    private const string Targets =
        "\"g\": {\"note\": \"x\", \"t\": {\"$type\": \"number\", \"$value\": 1, \"$description\": \"d\"}}, \"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}";

    [Theory]
    [InlineData("#")]
    [InlineData("")]
    [InlineData("#g/t")]
    [InlineData("#/g/t~2")]
    [InlineData("#/g/t~")]
    public void Spec_7_4_5_MalformedPointerIsReported(string pointer) =>
        ShouldReportAtPointer(pointer, TokenErrorKind.InvalidPointer);

    [Theory]
    [InlineData("other.tokens.json#/g/t")]
    [InlineData("https://example.com/tokens.json#/g/t")]
    [InlineData("/g/t")]
    public void Spec_6_6_2_ExternalRefIsReportedAndKeptRaw(string pointer) =>
        ShouldReportAtPointer(pointer, TokenErrorKind.ExternalReference);

    [Theory]
    [InlineData("#/nope")]
    [InlineData("#/nope/$value")]
    [InlineData("#/g/x/$value")]
    [InlineData("#/g/$value")]
    [InlineData("#/c/$value/nope")]
    [InlineData("#/c/$value/components/3")]
    [InlineData("#/c/$value/components/01")]
    [InlineData("#/c/$value/components/-")]
    [InlineData("#/c/$value/colorSpace/0")]
    [InlineData("#/g//t")]
    [InlineData("#/brand%20colors")]
    public void Spec_7_4_5_MissingPointerTargetIsReported(string pointer) =>
        ShouldReportAtPointer(pointer, TokenErrorKind.MissingPointerTarget);

    [Theory]
    [InlineData("#/g")]
    [InlineData("#/g/t/$type")]
    [InlineData("#/g/t/$description")]
    [InlineData("#/g/note")]
    [InlineData("#/g/t/child")]
    [InlineData("#/g/t/x.y")]
    [InlineData("#/g/t/")]
    [InlineData("#/$schema")]
    public void Spec_7_4_2_PointerToGroupOrMetadataIsReported(string pointer) =>
        ShouldReportAtPointer(pointer, TokenErrorKind.PointerTargetNotToken);

    // Matrix A07 (4): a load finding, since it is about the object itself; the token has no value.
    [Fact]
    public void Spec_7_1_2_RefAndValueTogetherIsReported()
    {
        const string Json = """{"a": {"$type": "number", "$value": 1}, "t": {"$type": "number", "$value": 2, "$ref": "#/a"}, "u": {"$value": "{t}"}}""";

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(Json, new TokenLoadOptions { Strict = strict });
            document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Column))
                .ShouldBe([(TokenErrorKind.RefAndValue, TokenErrorSeverity.Error, (string?)"t", Column(Json, "\"$ref\""))]);
        }

        var resolved = TypeDeterminationTests.Resolve(Json);
        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.DependsOnBrokenToken, (string?)"u")]);
        resolved.TryGet("t", out var t).ShouldBeTrue();
        t.IsBroken.ShouldBeTrue();
        t.BrokenBy.ShouldBeSameAs(t);
    }

    [Fact]
    public void Spec_6_7_4_CircularRefIsReported() => ShouldBeCycle(
        """{"a": {"$ref": "#/b"}, "b": {"$ref": "#/a/$value"}}""", "a -> b -> a", "a", "b");

    [Fact]
    public void Pointer_to_itself_is_circular() => ShouldBeCycle(
        """{"a": {"$type": "number", "$value": {"$ref": "#/a/$value"}}}""", "a -> a", "a");

    // T02.5.3: one graph holds both syntaxes, so a cycle through both is found.
    [Fact]
    public void Spec_6_7_4_MixedAliasAndRefCycleIsReported() => ShouldBeCycle(
        """{"a": {"$value": "{b}"}, "b": {"$ref": "#/c"}, "c": {"$value": {"$ref": "#/a/$value"}}}""", "a -> b -> c -> a", "a", "b", "c");

    // A pointer into a value that leads back to its own token: the walk meets a reference to it, a node of the same graph.
    // The token whose value holds that reference holds part of the loop, so it is circular too (matrix A26).
    [Fact]
    public void A_pointer_walk_that_meets_a_reference_back_is_circular() => ShouldBeCycle(
        """{"a": {"$type": "number", "$ref": "#/b/$value/x"}, "b": {"$type": "shadow", "$value": {"x": {"$ref": "#/a/$value"}}}}""", "a -> '#/a/$value' -> a", "a", "b");

    // Spec 6.7.4: a loop of $ref pointers inside a token's own value is found from that value alone, and the token has no
    // value; a pointer to a part of it outside the loop still resolves, whichever is resolved first.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_token_whose_own_value_loops_is_circular_with_or_without_anything_walking_in(bool holderFirst)
    {
        const string Holder = """ "h": {"$type": "border", "$value": {"x": {"$ref": "#/h/$value/x"}, "y": 7}}""";
        const string Others = """ "whole": {"$value": "{h}"}, "pointer": {"$ref": "#/h"}, "part": {"$type": "number", "$ref": "#/h/$value/y"}, "u": {"$type": "number", "$ref": "#/h/$value/x"}""";
        var json = "{" + (holderFirst ? Holder + "," + Others : Others + "," + Holder) + "}";

        var resolved = TypeDeterminationTests.Resolve(json);
        var alone = TypeDeterminationTests.Resolve("{" + Holder + "}");

        alone.Errors.Select(e => (e.Kind, e.Path, e.Column)).ShouldBe([(TokenErrorKind.CircularAlias, (string?)"h", ("{" + Holder).IndexOf("\"#/h/$value/x\"", StringComparison.Ordinal) + 1)]);
        resolved.Errors.Select(e => (e.Kind, e.Path, e.Column)).OrderBy(e => e.Path).ShouldBe(
        [
            (TokenErrorKind.CircularAlias, (string?)"h", At(json, Holder, "\"#/h/$value/x\"")),
            (TokenErrorKind.DependsOnBrokenToken, "pointer", At(json, Others, "\"#/h\"")),
            (TokenErrorKind.DependsOnBrokenToken, "u", At(json, Others, "\"#/h/$value/x\"")),
            (TokenErrorKind.DependsOnBrokenToken, "whole", json.IndexOf("\"{h}\"", StringComparison.Ordinal) + 1),
        ]);
        resolved.TryGet("h", out var h).ShouldBeTrue();
        h.IsBroken.ShouldBeTrue();
        h.Value.ShouldBeNull();
        resolved.TryGet("part", out var part).ShouldBeTrue();
        part.Value!.Value.GetRawText().ShouldBe("7");
        resolved.TryGet("whole", out var whole).ShouldBeTrue();
        whole.BrokenBy!.Path.ShouldBe("h");
    }

    // Pointers between two values that never come back to where they start are no loop, in either order.
    [Fact]
    public void Two_values_pointing_into_each_others_other_parts_resolve()
    {
        const string C = """ "c": {"$type": "border", "$value": {"a": {"$ref": "#/d/$value/b"}, "b": 1}}""";
        const string D = """ "d": {"$type": "border", "$value": {"a": {"$ref": "#/c/$value/b"}, "b": 2}}""";

        foreach (var json in new[] { "{" + C + "," + D + "}", "{" + D + "," + C + "}" })
        {
            var resolved = TypeDeterminationTests.Resolve(json);

            resolved.Errors.ShouldBeEmpty();
            resolved.Tokens.ShouldAllBe(t => !t.IsBroken);
        }
    }

    // An inherited copy has the defining token's value, loop and all, so it is circular at its own path too.
    [Fact]
    public void An_inherited_copy_of_a_looping_value_is_circular_at_its_own_path()
    {
        const string Json = """{"base": {"$type": "border", "h": {"$value": {"x": {"$ref": "#/base/h/$value/x"}}}}, "ext": {"$extends": "{base}"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        var at = Json.IndexOf("\"#/base/h/$value/x\"", StringComparison.Ordinal) + 1;
        resolved.Errors.Select(e => (e.Kind, e.Path, e.Column)).ShouldBe(
            [(TokenErrorKind.CircularAlias, (string?)"base.h", at), (TokenErrorKind.CircularAlias, "ext.h", at)]);
    }

    [Fact]
    public void A_token_whose_pointer_leads_to_a_broken_token_depends_on_it()
    {
        const string Json = """{"a": {"$ref": "#/b"}, "b": {"$ref": "#/nope"}, "c": {"$type": "number", "$ref": "#/b/$value/0"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe(
            [(TokenErrorKind.DependsOnBrokenToken, (string?)"a"), (TokenErrorKind.MissingPointerTarget, "b"), (TokenErrorKind.DependsOnBrokenToken, "c")]);
        resolved.TryGet("a", out var a).ShouldBeTrue();
        a.BrokenBy!.Path.ShouldBe("b");
    }

    // Spec 7.4.5 "Type mismatches": a whole-token pointer is typed by its target, like an alias.
    [Fact]
    public void Spec_7_4_5_RefToTokenOfAnotherTypeIsReported()
    {
        var json = "{" + Targets + """, "r": {"$type": "number", "$ref": "#/c"}}""";

        var resolved = TypeDeterminationTests.Resolve(json);

        resolved.Errors.Select(e => (e.Kind, e.Path, e.Column)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"r", Column(json, "\"#/c\""))]);
    }

    // The 1-based column of text within part, where part sits in json.
    private static int At(string json, string part, string text) =>
        json.IndexOf(part, StringComparison.Ordinal) + part.IndexOf(text, StringComparison.Ordinal) + 1;

    private static int Column(string json, string text)
    {
        var index = json.IndexOf(text, StringComparison.Ordinal);
        index.ShouldBeGreaterThanOrEqualTo(0, text);
        return index + 1;
    }

    // The pointer is tried in both places a $ref is read: as a reference token and as a $value object.
    private static void ShouldReportAtPointer(string pointer, TokenErrorKind kind)
    {
        foreach (var form in new[] { "{\"$type\": \"number\", \"$ref\": \"#P\"}", "{\"$type\": \"number\", \"$value\": {\"$ref\": \"#P\"}}" })
        {
            var json = "{" + Targets + ", \"r\": " + form.Replace("#P", pointer) + "}";
            foreach (var strict in new[] { false, true })
            {
                var resolved = TypeDeterminationTests.Resolve(json, strict);

                resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
                    [(kind, TokenErrorSeverity.Error, (string?)"r", 1, Column(json, "\"$ref\": ") + "\"$ref\": ".Length)], form + (strict ? " Strict" : string.Empty));
                resolved.TryGet("r", out var r).ShouldBeTrue();
                r.IsBroken.ShouldBeTrue();
                r.Value.ShouldBeNull();
                r.Type.ShouldBe("number");
            }
        }
    }

    private static void ShouldBeCycle(string json, string cycle, params string[] paths)
    {
        var resolved = TypeDeterminationTests.Resolve(json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe(paths.Select(p => (TokenErrorKind.CircularAlias, (string?)p)));
        resolved.Errors.ShouldAllBe(e => e.Message.Contains(cycle));
        foreach (var path in paths)
        {
            resolved.TryGet(path, out var token).ShouldBeTrue(path);
            token.IsBroken.ShouldBeTrue(path);
            token.IsInCycle.ShouldBeTrue(path);
        }
    }
}

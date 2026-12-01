using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Resolving;
using AmberIndex.Tests.Resolution;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// A <c>$ref</c> pointer walk inside values ends and stays linear on hostile input (QA on PR #37, B1, B2, S3): a reference
/// inside a value is one node of the reference graph, resolved once, so a walk that comes back to it is a cycle, not a
/// hang; a long pointer walks each segment once; and many pointers into one large value read it once. Each case runs under
/// a test-side guard, so a regression fails instead of hanging the run.
/// </summary>
public sealed class PointerWalkWorkTests
{
    private const int GuardSeconds = Guard.HangSeconds;

    // B1: the walk lands on the reference it is resolving, directly, through another token, or with a growing pointer.
    // Matrix A26: every token whose value holds a reference of the loop is broken and circular, at its first such reference,
    // whether or not anything walks in; a token whose walk only enters the loop depends on the first of them in the document.
    [Theory]
    [InlineData("""{"c": {"$type": "x-raw", "$value": {"x": {"$ref": "#/c/$value/x"}}}, "u": {"$type": "number", "$ref": "#/c/$value/x"}}""", "\"#/c/$value/x\"", null)]
    [InlineData("""{"c": {"$type": "x-raw", "$value": {"x": {"$ref": "#/d/$value/y"}}}, "d": {"$type": "x-raw", "$value": {"y": {"$ref": "#/c/$value/x"}}}, "u": {"$type": "number", "$ref": "#/c/$value/x"}}""", "\"#/d/$value/y\"", "\"#/c/$value/x\"")]
    [InlineData("""{"c": {"$type": "x-raw", "$value": {"x": {"$ref": "#/c/$value/x/x"}}}, "u": {"$type": "number", "$ref": "#/c/$value/x"}}""", "\"#/c/$value/x/x\"", null)]
    public void A_pointer_walk_that_loops_inside_values_breaks_every_token_holding_the_loop(string json, string cLoop, string? dLoop)
    {
        var resolved = Guard.Within(GuardSeconds, () => TypeDeterminationTests.Resolve(json));

        var expected = new List<(TokenErrorKind, TokenErrorSeverity, string?, int, int)>
        {
            (TokenErrorKind.CircularAlias, TokenErrorSeverity.Error, "c", 1, json.IndexOf(cLoop, StringComparison.Ordinal) + 1),
        };
        if (dLoop is not null)
        {
            expected.Add((TokenErrorKind.CircularAlias, TokenErrorSeverity.Error, "d", 1, json.IndexOf(dLoop, StringComparison.Ordinal) + 1));
        }

        expected.Add((TokenErrorKind.DependsOnBrokenToken, TokenErrorSeverity.Error, "u", 1, json.LastIndexOf("\"#/c/$value/x\"", StringComparison.Ordinal) + 1));
        resolved.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(expected);
        resolved.Errors[resolved.Errors.Count - 1].Message.ShouldContain("'c'", Case.Sensitive);
        resolved.TryGet("u", out var u).ShouldBeTrue();
        u.BrokenBy!.Path.ShouldBe("c");
        resolved.TryGet("c", out var c).ShouldBeTrue();
        c.IsBroken.ShouldBeTrue();
        c.Value.ShouldBeNull();
    }

    // Which token enters a loop first, or whether one does, must not change the report.
    [Fact]
    public void A_loop_inside_values_is_reported_the_same_whichever_token_enters_it_first()
    {
        const string Holder = """{"c": {"$type": "x-raw", "$value": {"x": {"$ref": "#/c/$value/y"}, "y": {"$ref": "#/c/$value/x"}}}""";
        const string EntersX = """ "u1": {"$type": "number", "$ref": "#/c/$value/x"}""";
        const string EntersY = """ "u2": {"$type": "number", "$ref": "#/c/$value/y"}""";

        var first = TypeDeterminationTests.Resolve(Holder + "," + EntersX + "," + EntersY + "}");
        var second = TypeDeterminationTests.Resolve(Holder + "," + EntersY + "," + EntersX + "}");
        var alone = TypeDeterminationTests.Resolve(Holder + "}");

        var holder = (TokenErrorKind.CircularAlias, (string?)"c", 1, Holder.IndexOf("\"#/c/$value/y\"", StringComparison.Ordinal) + 1);
        foreach (var resolved in new[] { first, second, alone })
        {
            resolved.Errors.Where(e => e.Path == "c" && e.Severity == TokenErrorSeverity.Error).Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe([holder]);
        }

        foreach (var resolved in new[] { first, second })
        {
            resolved.Errors.Where(e => e.Path != "c" && e.Severity == TokenErrorSeverity.Error).Select(e => (e.Kind, e.Path)).OrderBy(e => e.Path)
                .ShouldBe([(TokenErrorKind.DependsOnBrokenToken, (string?)"u1"), (TokenErrorKind.DependsOnBrokenToken, "u2")]);
        }
    }

    // B1: SetValue resolves the document, so a looping pointer anywhere must not hang an edit to another token.
    [Fact]
    public void An_edit_ends_in_a_document_with_a_looping_pointer()
    {
        var document = TokenDocument.Load("""{"$type": "number", "c": {"$type": "x-raw", "$value": {"x": {"$ref": "#/c/$value/x"}}}, "u": {"$ref": "#/c/$value/x"}, "n": {"$value": 1}}""");

        Guard.Within(GuardSeconds, () => document.SetValue("n", 2.0)).Applied.ShouldBeTrue();
    }

    // A reference met again on the way down, but not while it is resolving, is a repeat visit, not a cycle.
    [Fact]
    public void A_walk_through_the_same_reference_again_resolves()
    {
        var resolved = TypeDeterminationTests.Resolve("""{"c": {"$type": "x-raw", "$value": {"a": {"$ref": "#/c/$value"}, "y": 7}}, "u": {"$type": "number", "$ref": "#/c/$value/a/a/a/y"}}""");

        resolved.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).ShouldBeEmpty();
        resolved.TryGet("u", out var u).ShouldBeTrue();
        u.Value!.Value.GetRawText().ShouldBe("7");
    }

    // B2: a 40,000-segment pointer through one reference costs its length (it took 16.9 s, quadratic).
    [Fact]
    public void A_long_pointer_walk_is_linear()
    {
        const int Segments = 40_000;
        var json = new StringBuilder("""{"c": {"$type": "x-raw", "$value": {"x": {"$ref": "#/c/$value"}, "y": 1}}, "u": {"$type": "number", "$ref": "#/c/$value""");
        for (var i = 0; i < Segments; i++)
        {
            json.Append("/x");
        }

        var text = json.Append("/y\"}}").ToString();
        var document = TokenDocument.Load(text);
        TokenResolver.Resolve(TokenDocument.Load(text));

        var resolved = Measure(text.Length, () => TokenResolver.Resolve(document));

        resolved.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).ShouldBeEmpty();
        resolved.TryGet("u", out var u).ShouldBeTrue();
        u.Value!.Value.GetRawText().ShouldBe("1");
    }

    // S3: 20,000 pointers into one 20,000-member value read it once (it took 19.6 s, pointers times its size, with a string
    // per member read).
    [Fact]
    public void Many_pointers_into_one_large_value_read_it_once()
    {
        const int Count = 20_000;
        var json = new StringBuilder("""{"$type": "number", "big": {"$type": "x-raw", "$value": {""");
        for (var i = 0; i < Count; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"k").Append(i).Append("\": ").Append(i);
        }

        json.Append("}}");
        for (var i = 0; i < Count; i++)
        {
            json.Append(", \"r").Append(i).Append("\": {\"$ref\": \"#/big/$value/k").Append(i).Append("\"}");
        }

        var text = json.Append('}').ToString();
        var document = TokenDocument.Load(text);
        TokenResolver.Resolve(TokenDocument.Load(text));

        var resolved = Measure(text.Length, () => TokenResolver.Resolve(document));

        resolved.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).ShouldBeEmpty();
        resolved.TryGet("r19999", out var last).ShouldBeTrue();
        last.Value!.Value.GetRawText().ShouldBe("19999");
    }

    // Under the guard on every target; on net10.0 also within an allocation budget linear in the input.
    private static ResolvedTokens Measure(int inputLength, Func<ResolvedTokens> work) =>
        Guard.Within(GuardSeconds, () =>
        {
#if NET
            var before = GC.GetAllocatedBytesForCurrentThread();
            var result = work();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            allocated.ShouldBeLessThan((256L * inputLength) + (8L << 20), $"{allocated} bytes for {inputLength} characters of input");
            return result;
#else
            return work();
#endif
        });
}

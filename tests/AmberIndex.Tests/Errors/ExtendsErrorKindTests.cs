using System;
using System.Linq;
using System.Text;
using AmberIndex.Tests.Resolution;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// The error kinds of <c>$extends</c> (T02.6.1): a target that is missing or not a group, malformed reference text, a
/// circular inheritance chain at every group in it (spec 6.4, 6.4.4, 6.4.6, 6.7.4; conformance matrix A10, A14, A25), a
/// non-string <c>$extends</c> (a load finding), and a merged size past the limit; each at the extending group's
/// <c>$extends</c> value, an error in both modes. The group keeps its own content.
/// </summary>
public sealed class ExtendsErrorKindTests
{
    private const string Head = "{\"$type\": \"number\", \"tok\": {\"$value\": 1}, \"grp\": {\"x\": {\"$value\": 2}}, \"ext\": {\"$extends\": ";

    [Theory]
    [InlineData("\"{tok}\"")]
    [InlineData("\"#/tok\"")]
    [InlineData("\"#/grp/$type\"")]
    [InlineData("\"#/tok/$value\"")]
    [InlineData("\"#/tok/x.y\"")]
    public void Spec_6_4_ExtendsToTokenIsReported(string reference) =>
        ShouldReport(reference, TokenErrorKind.ExtendsTargetNotGroup);

    [Theory]
    [InlineData("\"{nope}\"")]
    [InlineData("\"#/nope\"")]
    [InlineData("\"{grp.x.y}\"")]
    [InlineData("\"{Grp}\"")]
    public void Spec_6_4_6_ExtendsMissingTargetIsReported(string reference) =>
        ShouldReport(reference, TokenErrorKind.MissingExtendsTarget);

    [Theory]
    [InlineData("\"{grp..x}\"", TokenErrorKind.InvalidAliasSyntax)]
    [InlineData("\"{}\"", TokenErrorKind.InvalidAliasSyntax)]
    [InlineData("\"#grp\"", TokenErrorKind.InvalidPointer)]
    [InlineData("\"grp\"", TokenErrorKind.ExternalReference)]
    [InlineData("\"other.json#/grp\"", TokenErrorKind.ExternalReference)]
    public void Malformed_extends_reference_is_reported(string reference, TokenErrorKind kind) =>
        ShouldReport(reference, kind);

    // Spec 6.4.5: $extends is a reference string; anything else is a property of the wrong JSON kind.
    [Fact]
    public void Non_string_extends_is_reported_at_load()
    {
        var json = Head + "{\"$ref\": \"#/grp\"}, \"y\": {\"$value\": 3}}}";

        TokenDocument.Load(json).Errors.Select(e => (e.Kind, e.Path, e.Column))
            .ShouldBe([(TokenErrorKind.InvalidPropertyValue, (string?)"ext", json.IndexOf("{\"$ref\"", StringComparison.Ordinal) + 1)]);
        var resolved = TypeDeterminationTests.Resolve(json);
        resolved.Errors.ShouldBeEmpty();
        resolved.TryGet("ext.y", out _).ShouldBeTrue();
        resolved.TryGet("ext.x", out _).ShouldBeFalse();
    }

    // Spec 6.4.4 Example 17 and 6.7.4 Example 23: an error at every group in the chain, each message naming it.
    [Fact]
    public void Spec_6_4_4_CircularExtendsIsReported_and_6_7_4_ExtendsCycleReportsEveryGroup()
    {
        const string Json = """{"$type": "number", "a": {"$extends": "{b}", "x": {"$value": 1}}, "b": {"$extends": "{c}"}, "c": {"$extends": "{a}"}, "d": {"$extends": "{a}"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, (string?)"a", 1, Column(Json, "\"{b}\"")),
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, "b", 1, Column(Json, "\"{c}\"")),
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, "c", 1, Column(Json, "\"{a}\"")),
        ]);
        resolved.Errors.ShouldAllBe(e => e.Message.Contains("'a'") && e.Message.Contains("'b'") && e.Message.Contains("'c'"));
        resolved.TryGet("a.x", out _).ShouldBeTrue();
        resolved.TryGet("d.x", out _).ShouldBeTrue();
        resolved.TryGet("b.x", out _).ShouldBeFalse();
    }

    // Spec 6.4.4 Example 16, matrix A14: extending an ancestor is a cycle through the group that contains it; the
    // ancestor, which has no $extends, is reported at its name.
    [Fact]
    public void Spec_6_4_4_ExtendingAncestorIsCircular()
    {
        const string Json = """{"$type": "number", "button": {"x": {"$value": 1}, "secondary": {"$extends": "{button}"}}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, (string?)"button", 1, Column(Json, "\"button\"")),
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, "button.secondary", 1, Column(Json, "\"{button}\"")),
        ]);
    }

    // QA S4: a group in a cycle only because it contains one keeps its own $extends to a group outside the cycle; only the
    // targets inside the cycle are dropped, and the group is reported at its name.
    [Fact]
    public void A_group_in_a_cycle_by_containment_keeps_its_target_outside_the_cycle()
    {
        const string Json = """{"$type": "number", "base": {"k": {"$value": 1}}, "g": {"$extends": "{base}", "sub": {"$extends": "{g}"}}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, (string?)"g", 1, Column(Json, "\"g\"")),
            (TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, "g.sub", 1, Column(Json, "\"{g}\"")),
        ]);
        resolved.TryGet("g.k", out var k).ShouldBeTrue();
        k.Node.Path.ShouldBe("base.k");
        resolved.TryGet("g.sub.k", out _).ShouldBeFalse();
    }

    // A target is a written group; one that exists only by inheritance is named as such.
    [Fact]
    public void A_target_that_exists_only_by_inheritance_says_so()
    {
        const string Json = """{"$type": "number", "base": {"inner": {"x": {"$value": 1}}}, "mid": {"$extends": "{base}"}, "ext": {"$extends": "{mid.inner}"}}""";

        var resolved = TypeDeterminationTests.Resolve(Json);

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingExtendsTarget, (string?)"ext")]);
        resolved.Errors[0].Message.ShouldContain("only by inheritance", Case.Sensitive);
    }

    // A group path written without braces is read as a pointer to another file (matrix A10); the message says how to fix it.
    [Fact]
    public void A_group_path_without_braces_hints_at_the_braces()
    {
        var resolved = TypeDeterminationTests.Resolve(Head + "\"grp\"}}");

        resolved.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.ExternalReference]);
        resolved.Errors[0].Message.ShouldContain("{grp}", Case.Sensitive);
    }

    // Phase 13: a long cycle is found without recursion, and its groups share one message naming ten of them.
    [Fact]
    public void A_long_extends_cycle_reports_every_group_with_one_short_message()
    {
        const int Groups = 10_000;
        var json = new StringBuilder("{");
        for (var i = 0; i < Groups; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"g").Append(i).Append("\": {\"$extends\": \"{g").Append((i + 1) % Groups).Append("}\"}");
        }

        var resolved = TypeDeterminationTests.Resolve(json.Append('}').ToString());

        resolved.Errors.Count.ShouldBe(Groups);
        resolved.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.CircularExtends);
        resolved.Errors.Select(e => e.Message).Distinct().ShouldHaveSingleItem().ShouldContain("and 9990 more", Case.Sensitive);
    }

    [Fact]
    public void Self_extension_is_circular()
    {
        const string Json = """{"a": {"$extends": "{a}"}}""";

        TypeDeterminationTests.Resolve(Json).Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe([(TokenErrorKind.CircularExtends, TokenErrorSeverity.Error, (string?)"a", 1, Column(Json, "\"{a}\""))]);
    }

    // T13.1.1 (pulled forward): groups that extend groups that each hold two extending groups double the merged tokens per
    // level, so a few hundred bytes would expand past any memory. The merge stops at the limit and says so once.
    [Fact]
    public void A_merge_past_the_limit_is_reported_once_and_stops()
    {
        var json = new StringBuilder("{\"$type\": \"number\", \"l0\": {\"t\": {\"$value\": 1}}");
        for (var level = 1; level <= 40; level++)
        {
            json.Append(", \"l").Append(level).Append("\": {\"a\": {\"$extends\": \"{l").Append(level - 1)
                .Append("}\"}, \"b\": {\"$extends\": \"{l").Append(level - 1).Append("}\"}}");
        }

        var resolved = TypeDeterminationTests.Resolve(json.Append('}').ToString());

        resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe([(TokenErrorKind.ExtendsTooLarge, TokenErrorSeverity.Error, (string?)null, 1, 1)]);
        resolved.Tokens.Count.ShouldBeLessThan(200_000);
    }

    private static int Column(string json, string text)
    {
        var index = json.IndexOf(text, StringComparison.Ordinal);
        index.ShouldBeGreaterThanOrEqualTo(0, text);
        return index + 1;
    }

    private static void ShouldReport(string reference, TokenErrorKind kind)
    {
        var json = Head + reference + ", \"y\": {\"$value\": 3}}}";
        foreach (var strict in new[] { false, true })
        {
            var resolved = TypeDeterminationTests.Resolve(json, strict);

            resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
                [(kind, TokenErrorSeverity.Error, (string?)"ext", 1, json.LastIndexOf(reference, StringComparison.Ordinal) + 1)], strict ? "Strict" : "lenient");
            resolved.TryGet("ext.y", out var y).ShouldBeTrue();
            y.IsBroken.ShouldBeFalse();
            resolved.TryGet("ext.x", out _).ShouldBeFalse();
        }
    }
}

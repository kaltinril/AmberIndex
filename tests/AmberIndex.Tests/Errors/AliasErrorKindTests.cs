using System;
using System.Linq;
using AmberIndex.Resolving;
using AmberIndex.Tests.Resolution;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// The error kinds of curly-brace aliases (T02.4.1, T02.4.2): invalid alias syntax, a missing target, an alias to a
/// group, a circular chain, a type mismatch and a dependent of a broken token (spec 7.1.1, 7.2.3, 7.4.5; conformance
/// matrix A15 to A17, A26), each at the referring token's path and its value's position, an error in both modes. An
/// error at one token never stops another from resolving.
/// </summary>
public sealed class AliasErrorKindTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("{a..b}")]
    [InlineData("{a{b}")]
    [InlineData("{a.$value}")]
    [InlineData("{a.$root.b}")]
    public void Spec_7_4_5_MalformedAliasIsReported(string alias)
    {
        var json = "{\"a\": {\"$value\": 1, \"$type\": \"number\"}, \"t\": {\"$value\": \"" + alias + "\", \"$type\": \"number\"}}";

        var resolved = ShouldReport(json, (TokenErrorKind.InvalidAliasSyntax, "t", ValueColumn(json, "t")));
        Broken(resolved, "t");
        Resolved(resolved, "a");
    }

    // Spec 5.2.2 takes the target's type only "if the token's value is a reference"; malformed braces name no target, so
    // the token is typed like one with a literal value, and is still in error. With no type, nothing more is reported.
    [Fact]
    public void Malformed_alias_is_typed_like_a_literal_and_stays_broken()
    {
        const string Json = "{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{a..b}\"}}, \"u\": {\"$value\": \"{}\"}}";

        var resolved = ShouldReport(Json,
            (TokenErrorKind.InvalidAliasSyntax, "g.t", ValueColumn(Json, "t")),
            (TokenErrorKind.InvalidAliasSyntax, "u", ValueColumn(Json, "u")));
        Broken(resolved, "g.t").Type.ShouldBe("number");
        Get(resolved, "g.t").TypeSource.ShouldBe(TypeSource.Group);
        Broken(resolved, "u").Type.ShouldBeNull();
    }

    [Fact]
    public void Spec_7_4_5_MissingAliasTargetIsReported()
    {
        const string Json = "{\"t\": {\"$value\": \"{nope.gone}\"}, \"u\": {\"$value\": 1, \"$type\": \"number\"}}";

        var resolved = ShouldReport(Json, (TokenErrorKind.MissingAliasTarget, "t", ValueColumn(Json, "t")));
        resolved.Errors[0].Message.ShouldContain("nope.gone", Case.Sensitive);
        Broken(resolved, "t").Type.ShouldBeNull();
        Resolved(resolved, "u");
    }

    // Matrix A17: a note member is not a token; 7.5.2: an alias cannot index into an array; names are case-sensitive.
    [Theory]
    [InlineData("{g.note}")]
    [InlineData("{arr.0}")]
    [InlineData("{G.t}")]
    [InlineData("{g.t.$value}x")]
    public void Spec_7_5_2_AliasToNonTokenMemberIsReported(string alias)
    {
        var json = "{\"g\": {\"note\": \"x\", \"t\": {\"$value\": 1, \"$type\": \"number\"}}, \"arr\": {\"$value\": [0, 1, 0, 1], \"$type\": \"cubicBezier\"}, \"a\": {\"$value\": \"" + alias + "\", \"$type\": \"number\"}}";
        if (alias.EndsWith("x", StringComparison.Ordinal))
        {
            // Not wholly in braces: a plain string, not an alias (A16).
            TypeDeterminationTests.Resolve(json).Errors.Select(e => e.Kind)
                .ShouldNotContain(TokenErrorKind.MissingAliasTarget);
            return;
        }

        ShouldReport(json, (TokenErrorKind.MissingAliasTarget, "a", ValueColumn(json, "a")));
    }

    [Fact]
    public void Spec_7_1_1_AliasToGroupIsReported()
    {
        const string Json = "{\"g\": {\"t\": {\"$value\": 1, \"$type\": \"number\"}}, \"a\": {\"$value\": \"{g}\", \"$type\": \"number\"}}";

        var resolved = ShouldReport(Json, (TokenErrorKind.AliasToGroup, "a", ValueColumn(Json, "a")));
        resolved.Errors[0].Message.ShouldNotContain("$root", Case.Sensitive);
    }

    // Matrix A15: the group's $root token is named with its $root segment, which the message suggests.
    [Fact]
    public void Spec_6_2_AliasToGroupWithRootIsReported()
    {
        const string Json = "{\"color\": {\"accent\": {\"$type\": \"number\", \"$root\": {\"$value\": 3}}}, \"a\": {\"$value\": \"{color.accent}\"}}";

        var resolved = ShouldReport(Json, (TokenErrorKind.AliasToGroup, "a", ValueColumn(Json, "a")));
        resolved.Errors[0].Message.ShouldContain("{color.accent.$root}", Case.Sensitive);
    }

    [Fact]
    public void Spec_7_2_3_SelfReferenceIsReported()
    {
        const string Json = "{\"a\": {\"$value\": \"{a}\", \"$type\": \"number\"}}";

        var resolved = ShouldReport(Json, (TokenErrorKind.CircularAlias, "a", ValueColumn(Json, "a")));
        resolved.Errors[0].Message.ShouldContain("a -> a", Case.Sensitive);
        Broken(resolved, "a").BrokenBy.ShouldBeSameAs(Get(resolved, "a"));
    }

    // Spec 7.2.3: an error "affecting all tokens in the circular chain", each message naming the whole cycle.
    [Fact]
    public void Spec_7_2_3_CycleReportsEveryTokenInChain()
    {
        const string Json = "{\"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{a}\"}, \"ok\": {\"$value\": 1, \"$type\": \"number\"}}";

        var resolved = ShouldReport(Json,
            (TokenErrorKind.CircularAlias, "a", ValueColumn(Json, "a")),
            (TokenErrorKind.CircularAlias, "b", ValueColumn(Json, "b")));
        resolved.Errors.ShouldAllBe(e => e.Message.Contains("a -> b -> a"));
        Broken(resolved, "a");
        Broken(resolved, "b");
        Resolved(resolved, "ok");
    }

    // A cycle's shared message names its first ten tokens from where the walk entered it, then how many more, and ends back
    // at the first; each token's own error path says which token it is.
    [Fact]
    public void Long_cycle_message_names_ten_tokens_then_how_many_more()
    {
        var json = "{" + string.Join(", ", Enumerable.Range(0, 12).Select(i => "\"t" + i + "\": {\"$value\": \"{t" + ((i + 1) % 12) + "}\"}")) + "}";

        var resolved = TypeDeterminationTests.Resolve(json);

        resolved.Errors.Select(e => e.Message).Distinct().ShouldBe(
            ["The reference chain t0 -> t1 -> t2 -> t3 -> t4 -> t5 -> t6 -> t7 -> t8 -> t9 -> ... (2 more) -> t0 is circular, so none of its tokens has a value (spec 7.2.3)."]);
        resolved.Errors.Select(e => e.Path).ShouldBe(Enumerable.Range(0, 12).Select(i => (string?)("t" + i)));
    }

    // Matrix A26: a token that leads into a cycle without being in it is not called circular.
    [Fact]
    public void Spec_7_2_3_TokenLeadingIntoCycleGetsUnresolvableError()
    {
        const string Json = "{\"lead\": {\"$value\": \"{a}\"}, \"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{a}\"}, \"late\": {\"$value\": \"{b}\"}}";

        var resolved = ShouldReport(Json,
            (TokenErrorKind.DependsOnBrokenToken, "lead", ValueColumn(Json, "lead")),
            (TokenErrorKind.CircularAlias, "a", ValueColumn(Json, "a")),
            (TokenErrorKind.CircularAlias, "b", ValueColumn(Json, "b")),
            (TokenErrorKind.DependsOnBrokenToken, "late", ValueColumn(Json, "late")));
        resolved.Errors[0].Message.ShouldContain("'a'", Case.Sensitive);
        Broken(resolved, "lead").BrokenBy.ShouldBeSameAs(Get(resolved, "a"));
        Broken(resolved, "late").BrokenBy.ShouldBeSameAs(Get(resolved, "a"));
    }

    // Spec 7.4.5 "Type mismatches": the alias's own $type against the target's resolved type, by name, for any type.
    [Theory]
    [InlineData("\"$type\": \"color\"", "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}")]
    [InlineData("\"$type\": \"vendor.b\"", "1")]
    public void Spec_7_4_5_AliasTypeMismatchIsReported(string targetType, string targetValue)
    {
        var json = "{\"c\": {\"$value\": " + targetValue + ", " + targetType + "}, \"g\": {\"$type\": \"color\", \"via\": {\"$value\": \"{c}\"}}, \"n\": {\"$value\": \"{g.via}\", \"$type\": \"number\"}}";

        var resolved = TypeDeterminationTests.Resolve(json);

        resolved.Errors.Where(e => e.Kind != TokenErrorKind.UnknownType).Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe([(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"n", 1, ValueColumn(json, "n"))]);
        Broken(resolved, "n").Type.ShouldBe("number");
        Resolved(resolved, "g.via").Type.ShouldBe(Get(resolved, "c").Type);
    }

    [Fact]
    public void Alias_with_the_same_explicit_type_as_its_target_resolves()
    {
        var resolved = TypeDeterminationTests.Resolve(
            "{\"c\": {\"$value\": 1, \"$type\": \"number\"}, \"n\": {\"$value\": \"{c}\", \"$type\": \"number\"}}");

        resolved.Errors.ShouldBeEmpty();
        Resolved(resolved, "n").ValueToken.ShouldBeSameAs(Get(resolved, "c"));
        Get(resolved, "n").TypeSource.ShouldBe(TypeSource.Explicit);
    }

    // A token whose target has no type, or whose chain ends at a missing target, is reported as dependent, naming the
    // token with the error; never silence.
    [Fact]
    public void Alias_chain_to_a_broken_token_reports_the_dependents()
    {
        const string Json = "{\"a\": {\"$value\": \"{b}\", \"$type\": \"number\"}, \"b\": {\"$value\": \"{c}\"}, \"c\": {\"$value\": \"{missing}\"}, \"d\": {\"$value\": \"{e}\"}, \"e\": {\"$value\": 1}}";

        var resolved = ShouldReport(Json,
            (TokenErrorKind.DependsOnBrokenToken, "a", ValueColumn(Json, "a")),
            (TokenErrorKind.DependsOnBrokenToken, "b", ValueColumn(Json, "b")),
            (TokenErrorKind.MissingAliasTarget, "c", ValueColumn(Json, "c")),
            (TokenErrorKind.DependsOnBrokenToken, "d", ValueColumn(Json, "d")),
            (TokenErrorKind.MissingType, "e", Column(Json, "\"e\": {")));
        resolved.Errors[0].Message.ShouldContain("'c'", Case.Sensitive);
        Broken(resolved, "a").BrokenBy.ShouldBeSameAs(Get(resolved, "c"));
        Broken(resolved, "d").BrokenBy.ShouldBeSameAs(Get(resolved, "e"));
    }

    // A $type that is not a string is reported once, where it is written (InvalidPropertyValue, a load finding); an
    // alias to that token depends on it.
    [Fact]
    public void Alias_to_a_token_with_a_non_string_type_depends_on_it()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": 5}, \"a\": {\"$value\": \"{t}\"}}";

        var resolved = ShouldReport(Json, (TokenErrorKind.DependsOnBrokenToken, "a", ValueColumn(Json, "a")));
        Broken(resolved, "a").BrokenBy.ShouldBeSameAs(Get(resolved, "t"));
    }

    private static int Column(string json, string text)
    {
        var index = json.IndexOf(text, StringComparison.Ordinal);
        index.ShouldBeGreaterThanOrEqualTo(0, text);
        return index + 1;
    }

    // The column of the $value value of the token named name, written as "name": {"$value": ...
    private static int ValueColumn(string json, string name) =>
        Column(json, "\"" + name + "\": {\"$value\": ") + ("\"" + name + "\": {\"$value\": ").Length;

    private static ResolvedToken Get(ResolvedTokens resolved, string path) => AliasResolutionTests.Get(resolved, path);

    private static ResolvedToken Broken(ResolvedTokens resolved, string path)
    {
        var token = Get(resolved, path);
        token.IsBroken.ShouldBeTrue(path);
        token.ValueToken.ShouldBeNull(path);
        token.BrokenBy.ShouldNotBeNull(path);
        return token;
    }

    private static ResolvedToken Resolved(ResolvedTokens resolved, string path)
    {
        var token = Get(resolved, path);
        token.IsBroken.ShouldBeFalse(path);
        token.ValueToken.ShouldNotBeNull(path);
        token.BrokenBy.ShouldBeNull(path);
        return token;
    }

    // The exact resolution errors, all errors in both modes.
    private static ResolvedTokens ShouldReport(string json, params (TokenErrorKind Kind, string Path, int Column)[] expected)
    {
        ResolvedTokens? lenient = null;
        foreach (var strict in new[] { false, true })
        {
            var resolved = TypeDeterminationTests.Resolve(json, strict);
            resolved.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
                .ShouldBe(expected.Select(e => (e.Kind, TokenErrorSeverity.Error, (string?)e.Path, 1, e.Column)), strict ? "Strict" : "lenient");
            resolved.Errors.ShouldAllBe(e => !string.IsNullOrWhiteSpace(e.Message));
            lenient ??= resolved;
        }

        return lenient!;
    }
}

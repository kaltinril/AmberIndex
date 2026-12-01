using System;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Setting a token's value to a curly-brace alias (F03.2, T03.2.4, T03.3.2; design "Edits are atomic per call: an edit
/// that would leave invalid JSON or a dangling alias is refused"): the alias text replaces only the <c>$value</c>, and an
/// alias that would name no token, name a group, close a cycle, contradict the token's own <c>$type</c>, or break another
/// token that resolved before is refused with the document unchanged.
/// </summary>
public sealed class AliasEditTests
{
    public static TheoryData<string> Variants { get; } = new(EditPairs.VariantNames);

    [Theory]
    [MemberData(nameof(Variants))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string variant)
    {
        var (before, after) = EditPairs.Variant("set-alias", variant);

        EditPairs.Check($"set-alias ({variant})", before, after, d => d.SetAlias("Enemy.Speed", "Base.Speed"));
    }

    [Fact]
    public void Alias_replaces_only_the_value_text()
    {
        var before = EditPairs.Before("set-alias");
        var document = TokenDocument.Load(before);
        var span = document.FindNode("Enemy.Speed")!.ValueMember!.ValueSpan;

        document.SetAlias("Enemy.Speed", "Base.Speed").Applied.ShouldBeTrue();

        EditAssert.ConfinedTo(before, document.ToUtf8Bytes(), span.Start, span.Length, Bytes.Utf8("\"{Base.Speed}\""));
    }

    [Fact]
    public void TokenPath_overload_writes_the_same_alias()
    {
        TokenPath.TryParse("Base.Speed", out var target).ShouldBeTrue();

        EditPairs.Check("set-alias", d => d.SetAlias("Enemy.Speed", target));
    }

    [Theory]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$type\": \"number\", \"$value\": 2}}", "b", "a", "\"{a}\"")]
    [InlineData("{\"acc\": {\"$root\": {\"$type\": \"number\", \"$value\": 1}}, \"b\": {\"$type\": \"number\", \"$value\": 2}}", "b", "acc.$root", "\"{acc.$root}\"")]
    [InlineData("{\"q\\\"b\": {\"x\": {\"$type\": \"number\", \"$value\": 1}}, \"b\": {\"$type\": \"number\", \"$value\": 2}}", "b", "q\"b.x", "\"{q\\\"b.x}\"")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": 2}}}", "g.t", "c", "\"{c}\"")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"m\": {\"$type\": \"number\", \"$value\": \"{nowhere}\"}}", "m", "a", "\"{a}\"")]
    public void Alias_to_a_token_is_written_escaped(string json, string path, string target, string text)
    {
        var document = TokenDocument.Load(json);

        var result = document.SetAlias(path, target);

        result.Error.ShouldBeNull();
        document.FindNode(path)!.RawValue!.Value.GetRawText().ShouldBe(text);
        document.Version.ShouldBe(1);
    }

    [Theory]
    [InlineData("\"{a}\"")]
    [InlineData("\"{\\u0061}\"")]
    public void Setting_the_current_alias_changes_nothing(string current)
    {
        var json = "{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$type\": \"number\", \"$value\": " + current + "}}";
        var document = TokenDocument.Load(json);

        document.SetAlias("b", "a").Applied.ShouldBeTrue();

        document.ToString().ShouldBe(json);
        document.Version.ShouldBe(0);
    }

    [Theory]
    [InlineData("a", "a")]
    [InlineData("b", "a")]
    [InlineData("c", "a")]
    public void Alias_that_would_close_a_cycle_is_refused(string path, string target)
    {
        var document = TokenDocument.Load(
            "{\"$type\": \"number\", \"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{c}\"}, \"c\": {\"$value\": 1}}");

        var error = EditAssert.Refused(document, d => d.SetAlias(path, target), TokenErrorKind.CircularAlias);

        error.Path.ShouldBe(path);
        error.Message.ShouldContain("circular", Case.Sensitive);
    }

    [Fact]
    public void Alias_to_a_missing_path_is_refused()
    {
        var document = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}}");

        var error = EditAssert.Refused(document, d => d.SetAlias("a", "nowhere.x"), TokenErrorKind.MissingAliasTarget);

        error.Path.ShouldBe("a");
        error.Message.ShouldContain("'nowhere.x'", Case.Sensitive);
    }

    [Fact]
    public void Alias_to_a_group_is_refused()
    {
        var document = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"g\": {\"x\": {\"$value\": 2}}}");

        EditAssert.Refused(document, d => d.SetAlias("a", "g"), TokenErrorKind.AliasToGroup).Path.ShouldBe("a");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a..b")]
    [InlineData("{a}")]
    [InlineData("$type")]
    [InlineData("a.$root.b")]
    public void Alias_with_a_malformed_target_is_refused(string target)
    {
        var document = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$value\": 2}}");

        EditAssert.Refused(document, d => d.SetAlias("a", target), TokenErrorKind.InvalidAliasSyntax).Path.ShouldBe("a");
    }

    [Fact]
    public void Default_TokenPath_is_a_malformed_target()
    {
        var document = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetAlias("a", default(TokenPath)), TokenErrorKind.InvalidAliasSyntax);
    }

    [Fact]
    public void Alias_whose_target_type_differs_from_the_tokens_own_type_is_refused()
    {
        var document = TokenDocument.Load("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"n\": {\"$type\": \"number\", \"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetAlias("n", "c"), TokenErrorKind.TypeMismatch).Path.ShouldBe("n");
    }

    [Fact]
    public void Alias_into_a_broken_chain_is_refused()
    {
        var document = TokenDocument.Load(
            "{\"$type\": \"number\", \"m\": {\"$value\": \"{nowhere}\"}, \"a\": {\"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetAlias("a", "m"), TokenErrorKind.DependsOnBrokenToken).Path.ShouldBe("a");
    }

    // An untyped alias takes its target's type (spec 5.2.2), so retargeting it changes its type, and a token that aliases
    // it with its own, different $type would stop resolving.
    [Fact]
    public void Alias_that_would_break_another_token_is_refused()
    {
        var document = TokenDocument.Load(
            "{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, "
            + "\"mid\": {\"$value\": \"{n}\"}, \"user\": {\"$type\": \"number\", \"$value\": \"{mid}\"}}");

        var error = EditAssert.Refused(document, d => d.SetAlias("mid", "c"), TokenErrorKind.TypeMismatch);

        error.Path.ShouldBe("mid");
        error.Message.ShouldContain("'user'", Case.Sensitive);
    }

    [Theory]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}}", "b", TokenErrorKind.PathNotFound)]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"g\": {\"x\": {\"$value\": 1}}}", "g", TokenErrorKind.PathNotFound)]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$ref\": \"#/a/$value\"}}", "r", TokenErrorKind.TypeMismatch)]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$value\": 1}, \"b\": {\"$value\": 2}}", "b", TokenErrorKind.DuplicateKey)]
    public void Alias_on_a_path_that_holds_no_settable_value_is_refused(string json, string path, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetAlias(path, "a"), kind).Path.ShouldBe(path);
    }

    [Fact]
    public void Null_arguments_throw_ArgumentNullException()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.SetAlias(null!, "a")).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.SetAlias("a", (string)null!)).ParamName.ShouldBe("targetPath");
        Should.Throw<ArgumentNullException>(() => document.SetAlias(null!, default(TokenPath))).ParamName.ShouldBe("path");
    }
}

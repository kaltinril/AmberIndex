using System;
using System.Collections.Generic;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Deleting tokens and groups (F03.6; design "Structural edits: ... delete tokens and groups", "an edit that would leave
/// ... a dangling alias is refused"): the member goes with its comma (or the previous member's, for a last member) and,
/// when it has its line to itself, its line; a comment on the lines directly above a member that starts its line goes
/// with it (accepted by default, 2026-11-30), and every other comment stays; an object left empty becomes <c>{}</c>; and a
/// delete that would leave an alias naming nothing is refused with the document unchanged.
/// </summary>
public sealed class DeleteEditTests
{
    private static readonly Dictionary<string, string> Pairs = new(StringComparer.Ordinal)
    {
        ["delete-first"] = "Enemy.Speed",
        ["delete-middle"] = "Enemy.Spread",
        ["delete-last"] = "Enemy.Range",
        ["delete-group"] = "Enemy",
        ["delete-only"] = "Enemy.Boss.Speed",
        ["delete-trailing-commas-last"] = "Enemy.Spread",
        ["delete-trailing-commas-first"] = "Enemy.Speed",
        ["delete-single-line-first"] = "Enemy.Speed",
        ["delete-single-line-last"] = "Enemy.Spread",
        ["delete-single-line-only"] = "g.a",
        ["delete-comment-above-last"] = "Enemy.Spread",
        ["delete-comments-first"] = "Enemy.Speed",
        ["delete-comment-above-group"] = "Enemy",
        ["delete-comment-block-ends-in-slashes"] = "Enemy.Spread",
        ["delete-comment-block-ends-mid-line"] = "Enemy.Spread",
    };

    public static TheoryData<string> PairNames { get; } = new(Pairs.Keys);

    public static TheoryData<string, string> LfPairVariants { get; } = EditPairs.WithVariants(Pairs.Keys);

    [Theory]
    [MemberData(nameof(PairNames))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string name) => EditPairs.Check(name, d => d.Delete(Pairs[name]));

    // Only a comment directly above goes: across a blank line it stays; a block and a line comment above both go.
    [Theory]
    [InlineData("{\n  \"$type\": \"number\",\n  // a\n\n  \"b\": {\"$value\": 1}\n}\n", "{\n  \"$type\": \"number\"\n  // a\n\n}\n")]
    [InlineData("{\n  \"$type\": \"number\",\n  /* one\n     two */\n  // three\n  \"b\": {\"$value\": 1}\n}\n", "{\n  \"$type\": \"number\"\n}\n")]
    [InlineData("{\n  \"$type\": \"number\",\n  /* one\n  /* two */\n  \"b\": {\"$value\": 1}\n}\n", "{\n  \"$type\": \"number\"\n}\n")]
    [InlineData("{\n  \"$type\": \"number\", // see /*\n  /* two */\n  \"b\": {\"$value\": 1}\n}\n", "{\n  \"$type\": \"number\" // see /*\n}\n")]
    [InlineData("{\n  \"$type\": \"number\",\n  // a line comment that ends */\n  \"b\": {\"$value\": 1}\n}\n", "{\n  \"$type\": \"number\"\n}\n")]
    public void Only_a_comment_directly_above_goes_with_the_member(string json, string expected)
    {
        var document = TokenDocument.Load(json);

        document.Delete("b").Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(LfPairVariants))]
    public void Edit_pair_keeps_its_line_endings_bom_and_indentation(string name, string variant)
    {
        var (before, after) = EditPairs.Variant(name, variant);

        EditPairs.Check($"{name} ({variant})", before, after, d => d.Delete(Pairs[name]));
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1}, \"r\": {\"$ref\": \"#/a\"}}", "r", "{\"a\": {\"$value\": 1}}")]
    [InlineData("{\"g\": {\"$root\": {\"$value\": 1}, \"x\": {\"$value\": 2}}}", "g.$root", "{\"g\": {\"x\": {\"$value\": 2}}}")]
    [InlineData("{\"g\": {\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$value\": \"{g.a}\"}}, \"c\": {\"$value\": 3}}", "g", "{\"c\": {\"$value\": 3}}")]
    [InlineData("{\"a\": {\"$value\": \"{nowhere}\"}, \"b\": {\"$value\": 2}}", "a", "{\"b\": {\"$value\": 2}}")]
    [InlineData("{\"a\": {\"$value\": 1}, \"ab\": {\"$value\": 2}, \"x\": {\"$value\": \"{ab}\"}}", "a", "{\"ab\": {\"$value\": 2}, \"x\": {\"$value\": \"{ab}\"}}")]
    public void Token_or_group_nothing_outside_aliases_is_deleted(string json, string path, string expected)
    {
        var document = TokenDocument.Load(json);

        document.Delete(path).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
        document.Version.ShouldBe(1);
    }

    [Theory]
    [InlineData("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$value\": \"{a}\"}}", "a", "b")]
    [InlineData("{\"$type\": \"number\", \"g\": {\"a\": {\"$value\": 1}}, \"b\": {\"$value\": \"{g.a}\"}}", "g", "b")]
    [InlineData("{\"$type\": \"number\", \"g\": {\"$root\": {\"$value\": 1}}, \"b\": {\"$value\": \"{g.$root}\"}}", "g", "b")]
    [InlineData("{\"$type\": \"number\", \"g\": {\"$root\": {\"$value\": 1}}, \"b\": {\"$value\": \"{g.$root}\"}}", "g.$root", "b")]
    [InlineData("{\"$type\": \"number\", \"g\": {\"x\": {\"$value\": 1}}, \"b\": {\"$value\": \"{g}\"}}", "g", "b")]
    [InlineData("{\"$type\": \"number\", \"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{a}\"}}", "a", "b")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, \"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}", "c", "b")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, \"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": 7, \"style\": \"solid\"}}}", "c", "b")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"x\": {\"$type\": \"custom\", \"$value\": {\"x\": [\"{c}\"]}}}", "c", "x")]
    public void Deleting_what_an_alias_names_is_refused(string json, string path, string referrer)
    {
        var document = TokenDocument.Load(json);

        var error = EditAssert.Refused(document, d => d.Delete(path), TokenErrorKind.MissingAliasTarget);

        error.Path.ShouldBe(path);
        error.Message.ShouldContain($"'{referrer}'", Case.Sensitive);
    }

    [Theory]
    [InlineData("{\n  \"a\": {\"$value\": 1},\n  \"b\": {\"$value\": 2}}", "b", "{\n  \"a\": {\"$value\": 1}}")]
    [InlineData("{ \"a\": {\"$value\": 1},\n  \"b\": {\"$value\": 2}\n}", "a", "{\n  \"b\": {\"$value\": 2}\n}")]
    [InlineData("{\"a\": {\"$value\": 1},\r\n  \"b\": {\"$value\": 2}\r\n}", "a", "{\r\n  \"b\": {\"$value\": 2}\r\n}")]
    public void Member_sharing_a_line_with_a_brace_leaves_no_stray_indent_or_space(string json, string path, string expected)
    {
        var document = TokenDocument.Load(json);

        document.Delete(path).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing")]
    [InlineData("a.$value")]
    [InlineData("a..b")]
    [InlineData("A")]
    public void Root_unknown_or_malformed_path_is_refused(string path)
    {
        var document = TokenDocument.Load("{\"a\": {\"$value\": 1}}");

        EditAssert.Refused(document, d => d.Delete(path), TokenErrorKind.PathNotFound).Path.ShouldBe(path);
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1}, \"a\": {\"$value\": 2}}", "a")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}, \"g\": {\"a\": {\"$value\": 2}}}", "g.a")]
    public void Deleting_a_duplicated_path_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.Delete(path), TokenErrorKind.DuplicateKey).Path.ShouldBe(path);
    }

    [Fact]
    public void Successive_deletes_leave_an_empty_document()
    {
        var document = TokenDocument.Load(EditPairs.Before("delete-first"));

        document.Delete("Enemy.Speed").Applied.ShouldBeTrue();
        document.Delete("Enemy.Range").Applied.ShouldBeTrue();
        document.Delete("Enemy.Spread").Applied.ShouldBeTrue();
        document.Delete("Enemy").Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\n  \"$type\": \"number\"\n}\n");
        document.Version.ShouldBe(4);
        TreeSpans.Check(document);
    }

    [Fact]
    public void Delete_then_add_restores_the_file()
    {
        var before = EditPairs.Before("delete-middle");
        var document = TokenDocument.Load(before);

        document.Delete("Enemy.Range").Applied.ShouldBeTrue();
        document.AddToken("Enemy.Range", null, "300", null).Applied.ShouldBeTrue();

        EditPairs.Visible(document.ToUtf8Bytes()).ShouldBe(EditPairs.Visible(before));
    }

    [Fact]
    public void A_document_that_cannot_be_read_refuses_with_its_load_error()
    {
        var document = TokenDocument.Load("{");

        EditAssert.Refused(document, d => d.Delete("a"), document.Errors[0].Kind).ShouldBeSameAs(document.Errors[0]);
    }

    [Fact]
    public void Null_path_throws_ArgumentNullException()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.Delete(null!)).ParamName.ShouldBe("path");
    }
}

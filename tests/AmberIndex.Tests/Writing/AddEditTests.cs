using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Adding tokens and groups (F03.5; design "Structural edits: add ... New entries copy the indentation and line endings of
/// their neighbours"): the new member is written in its group's style, at the end or at a given position among the
/// group's tokens and groups, creating any missing groups on its path, and every other byte stays as it was. Adding a path
/// that exists, a name the spec forbids, or a token that would not resolve is refused with the document unchanged.
/// </summary>
public sealed class AddEditTests
{
    private static readonly Dictionary<string, Func<TokenDocument, TokenEditResult>> Pairs = new(StringComparer.Ordinal)
    {
        ["add-token-end"] = d => d.AddToken("Enemy.Range", null, "300", "Attack range."),
        ["add-token-position"] = d => d.AddToken("Enemy.Range", "number", "300", null, 1),
        ["add-token-first"] = d => d.AddToken("Enemy.Range", null, "300", null, 0),
        ["add-token-empty-group"] = d => d.AddToken("Boss.Speed", "number", "60", null),
        ["add-token-inline-sibling"] = d => d.AddToken("Enemy.Range", null, "300", "Attack range."),
        ["add-token-new-groups"] = d => d.AddToken("Boss.Phase2.Speed", "number", "80", null),
        ["add-token-root"] = d => d.AddToken("Gravity", "number", "9.8", null),
        ["add-group"] = d => d.AddGroup("Enemy.Elite"),
        ["add-group-nested"] = d => d.AddGroup("Stage.One"),
        ["add-token-trailing-commas"] = d => d.AddToken("Enemy.Range", null, "300", null),
        ["add-token-new-group-trailing-commas"] = d => d.AddToken("Boss.Speed", "number", "60", null),
        ["add-token-compact"] = d => d.AddToken("Enemy.Range", null, "300", null),
        ["add-token-compact-new-groups"] = d => d.AddToken("Boss.Phase2.Speed", "number", "80", null),
        ["add-token-comments-end"] = d => d.AddToken("Enemy.Range", null, "300", null),
        ["add-token-comments-position"] = d => d.AddToken("Enemy.Range", null, "300", null, 1),
        ["add-token-multiline-value"] = d => d.AddToken("Enemy.Curve", "cubicBezier", "[\n    0.25,\n    0.1,\n    0.25,\n    1\n]", null),
        ["add-token-mixed-endings"] = d => d.AddToken("a.y", null, "3", null),
        ["add-token-tabs-crlf-no-final-newline"] = d => d.AddToken("Enemy.Range", null, "300", null),
    };

    // Strict reports trailing commas, so there new text writes none (Strict_document_gets_no_new_trailing_comma).
    private static readonly HashSet<string> LenientOnly = new(StringComparer.Ordinal) { "add-token-trailing-commas", "add-token-new-group-trailing-commas" };

    public static TheoryData<string> PairNames { get; } = new(Pairs.Keys);

    public static TheoryData<string, string> LfPairVariants { get; } = EditPairs.WithVariants(
        Pairs.Keys.Where(name => name is not ("add-token-mixed-endings" or "add-token-tabs-crlf-no-final-newline")));

    [Theory]
    [MemberData(nameof(PairNames))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string name) => EditPairs.Check(name, Pairs[name], LenientOnly.Contains(name));

    [Theory]
    [MemberData(nameof(LfPairVariants))]
    public void Edit_pair_keeps_its_line_endings_bom_and_indentation(string name, string variant)
    {
        var (before, after) = EditPairs.Variant(name, variant);

        EditPairs.Check($"{name} ({variant})", before, after, Pairs[name], LenientOnly.Contains(name));
    }

    [Fact]
    public void Added_token_reads_back_with_its_members()
    {
        var document = TokenDocument.Load(EditPairs.Before("add-token-end"));

        document.AddToken("Enemy.Range", "number", "{\"x\": [1, \"\\u00e9\"]}", "Says \"far\".").Applied.ShouldBeFalse();
        document.AddToken("Enemy.Range", "dimension", "{\"value\": 4, \"unit\": \"px\"}", "Says \"far\".").Error.ShouldBeNull();

        var token = document.FindNode("Enemy.Range").ShouldNotBeNull();
        token.TypeMember!.Text.ShouldBe("dimension");
        token.Description.ShouldBe("Says \"far\".");
        token.RawValue!.Value.GetRawText().ShouldBe("{\"value\": 4, \"unit\": \"px\"}");
    }

    [Theory]
    [InlineData("{}", "a", "{\n  \"a\": {}\n}")]
    [InlineData("{\"g\": {\"a\": {\"$type\": \"number\", \"$value\": 1}}}", "g.b", "{\"g\": {\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {}}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}}}", "g.h.i", "{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}, \"h\": {\"i\": {}}}}")]
    [InlineData("{\"q\\\"\": {}}", "q\".r\\s", "{\"q\\\"\": {\"r\\\\s\": {}}}")]
    public void Group_is_added_in_the_style_of_its_container(string json, string path, string expected)
    {
        var document = TokenDocument.Load(json);

        document.AddGroup(path).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1}}", "$root", "{\"a\": {\"$value\": 1}, \"$root\": {\"$type\": \"number\", \"$value\": 2}}")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}}", "g.$root", "{\"g\": {\"a\": {\"$value\": 1}, \"$root\": {\"$type\": \"number\", \"$value\": 2}}}")]
    public void Root_token_is_added_to_a_group(string json, string path, string expected)
    {
        var document = TokenDocument.Load(json);

        document.AddToken(path, "number", "2", null).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData("{\"$type\": \"number\", \"a\": {\"$value\": 1}}", null, "\"{a}\"")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}}", null, "\"{a}\"")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}}", "number", "\"{a}\"")]
    [InlineData("{\"$type\": \"number\", \"a\": {\"$value\": 1}}", null, "2.50")]
    [InlineData("{\"a\": {\"$value\": 1}}", "boolean", "true")]
    public void Token_that_resolves_is_added(string json, string? type, string value)
    {
        var document = TokenDocument.Load(json);

        document.AddToken("b", type, value, null).Error.ShouldBeNull();

        document.FindNode("b")!.RawValue!.Value.GetRawText().ShouldBe(value);
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1}}", "a")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}}", "g")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}}", "g.a")]
    [InlineData("{\"g\": {\"note\": 5}}", "g.note")]
    [InlineData("{\"g\": {\"note\": 5}}", "g.note.x")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}, \"g\": {\"b\": {\"$value\": 1}}}", "g.c")]
    [InlineData("{\"g\": {\"$root\": {\"$value\": 1}}}", "g.$root")]
    public void Adding_a_name_that_exists_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.AddToken(path, "number", "1", null), TokenErrorKind.DuplicateKey).Path.ShouldBe(path);
        if (!path.EndsWith("$root", StringComparison.Ordinal))
        {
            EditAssert.Refused(document, d => d.AddGroup(path), TokenErrorKind.DuplicateKey).Path.ShouldBe(path);
        }
    }

    [Theory]
    [InlineData("a.x")]
    [InlineData("a.x.y")]
    [InlineData("r.x")]
    [InlineData("g.$root.x")]
    public void Adding_under_a_token_is_refused(string path)
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$ref\": \"#/a\"}, \"g\": {\"$root\": {\"$type\": \"number\", \"$value\": 1}}}");

        var kind = path.Contains("$root.", StringComparison.Ordinal) ? TokenErrorKind.InvalidName : TokenErrorKind.ValueAndChildren;
        EditAssert.Refused(document, d => d.AddToken(path, "number", "1", null), kind).Path.ShouldBe(path);
        EditAssert.Refused(document, d => d.AddGroup(path), kind).Path.ShouldBe(path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a..b")]
    [InlineData(".a")]
    [InlineData("a.")]
    [InlineData("a.{b}")]
    [InlineData("a.$type")]
    [InlineData("$extends")]
    public void Adding_a_name_the_spec_forbids_is_refused(string path)
    {
        var document = TokenDocument.Load("{\"a\": {}}");

        EditAssert.Refused(document, d => d.AddToken(path, "number", "1", null), TokenErrorKind.InvalidName).Path.ShouldBe(path);
        EditAssert.Refused(document, d => d.AddGroup(path), TokenErrorKind.InvalidName).Path.ShouldBe(path);
    }

    [Fact]
    public void A_root_group_is_refused()
    {
        var document = TokenDocument.Load("{\"g\": {}}");

        EditAssert.Refused(document, d => d.AddGroup("g.$root"), TokenErrorKind.InvalidRootToken).Path.ShouldBe("g.$root");
    }

    [Theory]
    [InlineData(null, "1", TokenErrorKind.MissingType)]
    [InlineData("number", "\"fast\"", TokenErrorKind.TypeMismatch)]
    [InlineData("number", "1e400", TokenErrorKind.NumberOutOfRange)]
    [InlineData("number", "\"{nowhere}\"", TokenErrorKind.MissingAliasTarget)]
    [InlineData("number", "\"{g}\"", TokenErrorKind.AliasToGroup)]
    [InlineData("number", "\"{c}\"", TokenErrorKind.TypeMismatch)]
    [InlineData("number", "\"{n..x}\"", TokenErrorKind.InvalidAliasSyntax)]
    [InlineData("number", "\"{broken}\"", TokenErrorKind.DependsOnBrokenToken)]
    [InlineData("border", "{\"color\": \"{nowhere}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("number", "1 2", TokenErrorKind.MalformedJson)]
    [InlineData("number", "", TokenErrorKind.MalformedJson)]
    public void Token_that_would_not_resolve_is_refused(string? type, string value, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"g\": {\"x\": {\"$type\": \"number\", \"$value\": 1}}, "
            + "\"broken\": {\"$type\": \"number\", \"$value\": \"{nowhere}\"}}");

        EditAssert.Refused(document, d => d.AddToken("n", type, value, null), kind).Path.ShouldBe("n");
    }

    // Theory data is serialized, which replaces an unpaired surrogate, so the test writes it in: # stands for one.
    [Theory]
    [InlineData("a#")]
    [InlineData("g.#b")]
    public void Name_with_an_unpaired_surrogate_is_refused(string written)
    {
        var path = written.Replace("#", "\uDC00");
        var document = TokenDocument.Load("{\"$type\": \"number\", \"g\": {}}");

        EditAssert.Refused(document, d => d.AddToken(path, null, "1", null), TokenErrorKind.InvalidUtf8).Path.ShouldBe(path);
        EditAssert.Refused(document, d => d.AddGroup(path), TokenErrorKind.InvalidUtf8).Path.ShouldBe(path);
    }

    // A name written with an escaped unpaired surrogate keeps the surrogate, so it is the only name a path holding one
    // could match; that member is raw content, which no edit may write into.
    [Fact]
    public void Path_through_a_name_with_an_escaped_unpaired_surrogate_is_refused()
    {
        var document = TokenDocument.Load("{\"$type\": \"number\", \"\\ud800\": {}}");

        EditAssert.Refused(document, d => d.AddGroup("\uD800.x"), TokenErrorKind.InvalidUtf8);
        EditAssert.Refused(document, d => d.AddToken("\uD800.x", null, "1", null), TokenErrorKind.InvalidUtf8);
    }

    [Fact]
    public void Type_value_or_description_with_an_unpaired_surrogate_is_refused()
    {
        var document = TokenDocument.Load("{\"$type\": \"number\"}");

        EditAssert.Refused(document, d => d.AddToken("a", "number\uD800", "1", null), TokenErrorKind.InvalidUtf8).Path.ShouldBe("a");
        EditAssert.Refused(document, d => d.AddToken("a", null, "\"\uD800\"", null), TokenErrorKind.InvalidUtf8).Path.ShouldBe("a");
        EditAssert.Refused(document, d => d.AddToken("a", null, "1", "x\uD800"), TokenErrorKind.InvalidUtf8).Path.ShouldBe("a");
    }

    [Theory]
    [InlineData(0, "{\"g\": {\"$type\": \"number\", \"n\": {\"$value\": 9}, \"a\": {\"$value\": 1}, \"note\": 2, \"b\": {}, \"$extensions\": {}}}")]
    [InlineData(1, "{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}, \"note\": 2, \"n\": {\"$value\": 9}, \"b\": {}, \"$extensions\": {}}}")]
    [InlineData(2, "{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}, \"note\": 2, \"b\": {}, \"$extensions\": {}, \"n\": {\"$value\": 9}}}")]
    public void Position_counts_the_groups_tokens_and_groups(int index, string expected)
    {
        var document = TokenDocument.Load("{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}, \"note\": 2, \"b\": {}, \"$extensions\": {}}}");

        document.AddToken("g.n", null, "9", null, index).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Fact]
    public void Position_past_the_last_child_is_refused()
    {
        var document = TokenDocument.Load("{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}}}");

        EditAssert.Refused(document, d => d.AddToken("g.n", null, "9", null, 2), TokenErrorKind.PathNotFound).Path.ShouldBe("g.n");
    }

    [Fact]
    public void Negative_position_throws_ArgumentOutOfRangeException()
    {
        var document = TokenDocument.Load("{\"$type\": \"number\"}");

        Should.Throw<ArgumentOutOfRangeException>(() => document.AddToken("a", null, "1", null, -1)).ParamName.ShouldBe("index");
    }

    [Fact]
    public void A_document_that_cannot_be_read_refuses_with_its_load_error()
    {
        var document = TokenDocument.Load("[]");

        EditAssert.Refused(document, d => d.AddGroup("a"), document.Errors[0].Kind).ShouldBeSameAs(document.Errors[0]);
        EditAssert.Refused(document, d => d.AddToken("a", "number", "1", null), document.Errors[0].Kind).ShouldBeSameAs(document.Errors[0]);
    }

    // A raw type reads every braced string inside its value as an alias; a composite type only those at its parser's alias
    // positions (matrix A18), such as a border's color, even when another sub-value is invalid.
    [Theory]
    [InlineData("border", "\"\\ud800\"", TokenErrorKind.InvalidUtf8)]
    [InlineData("custom", "\"\\ud800\"", TokenErrorKind.InvalidUtf8)]
    [InlineData("custom", "{\"\\udc00x\": 1}", TokenErrorKind.InvalidUtf8)]
    [InlineData("custom", "{\"x\": \"{nope}\"}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("border", "{ \"color\": \"{nope}\", \"width\": {\"value\": 7, \"unit\": \"px\"}, \"style\": \"solid\" }", TokenErrorKind.MissingAliasTarget)]
    [InlineData("custom", "{ \"color\": \"{nope}\", \"width\": 7, \"style\": \"solid\" }", TokenErrorKind.MissingAliasTarget)]
    public void Value_that_would_add_an_error_or_a_dangling_alias_is_refused(string type, string value, TokenErrorKind kind)
    {
        var document = TokenDocument.Load("{\"c\": {\"$type\": \"color\", \"$value\": \"#fff\"}}");

        EditAssert.Refused(document, d => d.AddToken("d", type, value, null), kind).Path.ShouldBe("d");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void Empty_or_blank_type_is_refused(string type)
    {
        var document = TokenDocument.Load("{\"$type\": \"number\"}");

        EditAssert.Refused(document, d => d.AddToken("a", type, "1", null), TokenErrorKind.InvalidPropertyValue).Path.ShouldBe("a");
    }

    [Fact]
    public void First_position_when_the_first_member_shares_the_opening_line_goes_on_its_own_line()
    {
        var document = TokenDocument.Load("{ \"a\": {\"$type\": \"number\", \"$value\": 1},\n  \"b\": {\"$type\": \"number\", \"$value\": 2}\n}");

        document.AddToken("n", "number", "3", null, 0).Error.ShouldBeNull();

        document.ToString().ShouldBe(
            "{\n  \"n\": {\"$type\": \"number\", \"$value\": 3},\n  \"a\": {\"$type\": \"number\", \"$value\": 1},\n  \"b\": {\"$type\": \"number\", \"$value\": 2}\n}");
    }

    [Fact]
    public void Block_comment_that_follows_the_last_member_stays_with_it()
    {
        var document = TokenDocument.Load("{\n  \"a\": {\"$type\": \"number\", \"$value\": 1} /* about a,\n     two lines */\n}");

        document.AddToken("b", "number", "2", null).Error.ShouldBeNull();

        document.ToString().ShouldBe(
            "{\n  \"a\": {\"$type\": \"number\", \"$value\": 1}, /* about a,\n     two lines */\n  \"b\": {\"$type\": \"number\", \"$value\": 2}\n}");
    }

    // Strict reports every trailing comma as an error, so new text never writes one there, even in a file that uses them.
    [Fact]
    public void Strict_document_gets_no_new_trailing_comma()
    {
        var before = EditPairs.Before("add-token-trailing-commas");
        var options = new TokenLoadOptions { Strict = true };

        var token = TokenDocument.Load(before, options);
        token.AddToken("Enemy.Range", null, "300", null).Error.ShouldBeNull();
        EditPairs.Text(token.ToUtf8Bytes()).ShouldBe(EditPairs.Text(before).Replace(
            "    \"Spread\": { \"$value\": 1.5, },\n", "    \"Spread\": { \"$value\": 1.5, },\n    \"Range\": { \"$value\": 300 }\n"));

        var group = TokenDocument.Load(before, options);
        group.AddGroup("Boss.Phase").Error.ShouldBeNull();
        EditPairs.Text(group.ToUtf8Bytes()).ShouldBe(EditPairs.Text(before).Replace(
            "  },\n}", "  },\n  \"Boss\": {\n    \"Phase\": {}\n  }\n}"));

        foreach (var document in new[] { token, group })
        {
            Violations(document).ShouldBeLessThanOrEqualTo(Violations(TokenDocument.Load(before, options)));
        }

        var described = TokenDocument.Load("{\"g\": {\"a\": {\"$value\": 1,},},}", options);
        described.SetDescription("g.a", "x").Error.ShouldBeNull();
        described.ToString().ShouldBe("{\"g\": {\"a\": {\"$value\": 1, \"$description\": \"x\"},},}");
    }

    [Fact]
    public void Null_arguments_throw_ArgumentNullException()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.AddToken(null!, "number", "1", null)).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.AddToken("a", "number", null!, null)).ParamName.ShouldBe("valueJson");
        Should.Throw<ArgumentNullException>(() => document.AddToken(null!, "number", "1", null, 0)).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.AddGroup(null!)).ParamName.ShouldBe("path");
    }

    private static int Violations(TokenDocument document) => document.Errors.Count(e => e.Kind == TokenErrorKind.StrictJsonViolation);
}

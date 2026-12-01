using System;
using System.Collections.Generic;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Renaming and moving tokens and groups (F03.7; design "Renaming or moving a token rewrites every alias that points at
/// it, in the same file and in other loaded layers"): the item is renamed or moved in every layer that writes it, and every
/// reference to it or to anything in it is rewritten in every layer (curly aliases at the positions the token's type reads
/// one, <c>$ref</c> pointers, <c>$extends</c>), each document in one splice batch; a rename or move that would leave the
/// set worse is refused with every document unchanged.
/// </summary>
public sealed class RenameMoveTests
{
    private static readonly Dictionary<string, Func<TokenSet, TokenEditResult>> Pairs = new(StringComparer.Ordinal)
    {
        ["rename-token"] = s => s.Rename("colors.red", "crimson"),
        ["rename-group"] = s => s.Rename("colors", "palette"),
        ["move-token"] = s => s.Move("colors.red", "swatches"),
        ["move-deeper"] = s => s.Move("colors.red", "colors.shades"),
    };

    public static TheoryData<string> PairNames { get; } = new(Pairs.Keys);

    public static TheoryData<string, string> LfPairVariants { get; } = EditPairs.WithVariants(Pairs.Keys);

    [Theory]
    [MemberData(nameof(PairNames))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string name) => EditPairs.Check(name, d => InOwnSet(d, Pairs[name]));

    [Theory]
    [MemberData(nameof(LfPairVariants))]
    public void Edit_pair_keeps_its_line_endings_bom_and_indentation(string name, string variant)
    {
        var (before, after) = EditPairs.Variant(name, variant);

        EditPairs.Check($"{name} ({variant})", before, after, d => InOwnSet(d, Pairs[name]));
    }

    [Fact]
    public void Spec_7_5_1_RenameRewritesAliases()
    {
        var (set, document) = Single("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$value\": \"{a}\"}, \"c\": {\"$ref\": \"#/a/$value\"}}");

        set.Rename("a", "z").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"$type\": \"number\", \"z\": {\"$value\": 1}, \"b\": {\"$value\": \"{z}\"}, \"c\": {\"$ref\": \"#/z/$value\"}}");
        set.GetDouble("b").ShouldBe(1);
        set.GetDouble("z").ShouldBe(1);
    }

    [Fact]
    public void Spec_5_1_1_RenameToNameWithPeriodIsRefused()
    {
        var (set, document) = Single("{\"$type\": \"number\", \"a\": {\"$value\": 1}}");

        var error = Refused(set, s => s.Rename("a", "b.c"), TokenErrorKind.InvalidName, document);

        error.Path.ShouldBe("a");
    }

    [Fact]
    public void Spec_5_2_4_AliasTextInDeprecatedIsNotRewrittenOnRename()
    {
        var (set, document) = Single("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$deprecated\": \"Use {a} instead.\", \"$value\": \"{a}\"}}");

        set.Rename("a", "z").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"$type\": \"number\", \"z\": {\"$value\": 1}, \"b\": {\"$deprecated\": \"Use {a} instead.\", \"$value\": \"{z}\"}}");
    }

    [Fact]
    public void Spec_9_CompositeSubValueAliasRewrittenOnRename()
    {
        var (set, document) = Single(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, "
            + "\"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}");

        set.Rename("c", "ink").Error.ShouldBeNull();

        document.ToString().ShouldBe(
            "{\"ink\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, "
            + "\"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{ink}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}");
    }

    [Fact]
    public void Rename_reads_past_a_value_member_name_with_an_escaped_unpaired_surrogate()
    {
        // The reference walk looks for {"$ref"} objects inside every value; such a name has no text and is no "$ref".
        var (set, document) = Single("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"o\": {\"$value\": {\"x\": {\"\\ud800\": 1}}}, \"b\": {\"$value\": \"{a}\"}}");

        set.Rename("a", "z").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"$type\": \"number\", \"z\": {\"$value\": 1}, \"o\": {\"$value\": {\"x\": {\"\\ud800\": 1}}}, \"b\": {\"$value\": \"{z}\"}}");
    }

    [Fact]
    public void Rename_reaches_every_layer_that_writes_the_item_or_names_it()
    {
        var set = new TokenSet();
        var bottom = TokenDocument.Load("{\"Enemy\": {\"$type\": \"number\", \"Speed\": {\"$value\": 120}}}");
        var top = TokenDocument.Load("{\"Enemy\": {\"Speed\": {\"$value\": 150}}, \"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": \"{Enemy.Speed}\"}}}");
        set.AddLayer(bottom);
        set.AddLayer(top);

        set.Rename("Enemy.Speed", "Pace").Error.ShouldBeNull();

        bottom.ToString().ShouldBe("{\"Enemy\": {\"$type\": \"number\", \"Pace\": {\"$value\": 120}}}");
        top.ToString().ShouldBe("{\"Enemy\": {\"Pace\": {\"$value\": 150}}, \"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": \"{Enemy.Pace}\"}}}");
        (bottom.Version, top.Version).ShouldBe((1, 1));
        set.GetDouble("Boss.Speed").ShouldBe(150);
    }

    [Fact]
    public void Move_into_a_group_another_layer_does_not_write_creates_it_there()
    {
        var set = new TokenSet();
        var bottom = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"g\": {\"x\": {\"$value\": 2}}}");
        var top = TokenDocument.Load("{\"a\": {\"$value\": 3}, \"r\": {\"$value\": \"{a}\"}}");
        set.AddLayer(bottom);
        set.AddLayer(top);

        set.Move("a", "g").Error.ShouldBeNull();

        bottom.ToString().ShouldBe("{\"$type\": \"number\", \"g\": {\"x\": {\"$value\": 2}, \"a\": {\"$value\": 1}}}");
        top.ToString().ShouldBe("{\"r\": {\"$value\": \"{g.a}\"}, \"g\": {\"a\": {\"$value\": 3}}}");
        set.GetDouble("r").ShouldBe(3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{x}")]
    [InlineData("$x")]
    [InlineData("a}")]
    public void Rename_to_a_name_the_spec_forbids_is_refused(string name)
    {
        var (set, document) = Single("{\"$type\": \"number\", \"a\": {\"$value\": 1}}");

        Refused(set, s => s.Rename("a", name), TokenErrorKind.InvalidName, document).Path.ShouldBe("a");
    }

    [Theory]
    [InlineData("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$value\": 2}}", "a")]
    [InlineData("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": 5}", "a")]
    [InlineData("{\"$type\": \"number\", \"g\": {\"$extends\": \"{base}\", \"a\": {\"$value\": 1}}, \"base\": {\"b\": {\"$value\": 2}}}", "g.a")]
    public void Rename_to_a_path_that_exists_is_refused(string json, string path)
    {
        var (set, document) = Single(json);

        Refused(set, s => s.Rename(path, "b"), TokenErrorKind.DuplicateKey, document).Path.ShouldBe(path);
    }

    [Fact]
    public void Rename_to_a_name_another_layer_uses_is_refused()
    {
        var set = new TokenSet();
        var bottom = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}}");
        var top = TokenDocument.Load("{\"b\": {\"$value\": 2}}");
        set.AddLayer(bottom);
        set.AddLayer(top);

        Refused(set, s => s.Rename("a", "b"), TokenErrorKind.DuplicateKey, bottom, top);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("")]
    [InlineData("a..b")]
    [InlineData("ext.p")]
    public void Rename_of_a_path_no_layer_writes_is_refused(string path)
    {
        var (set, document) = Single("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\"}}");

        Refused(set, s => s.Rename(path, "q"), TokenErrorKind.PathNotFound, document).Path.ShouldBe(path);
    }

    [Theory]
    [InlineData("g", "g")]
    [InlineData("g", "g.h")]
    [InlineData("g.t", "g.t")]
    [InlineData("g.t", "missing")]
    [InlineData("g", "g.t")]
    public void Move_into_itself_a_token_or_nothing_is_refused(string path, string parent)
    {
        var (set, document) = Single("{\"$type\": \"number\", \"g\": {\"h\": {}, \"t\": {\"$value\": 1}}}");

        Refused(set, s => s.Move(path, parent), TokenErrorKind.PathNotFound, document).Path.ShouldBe(path);
    }

    [Fact]
    public void Move_to_a_group_that_already_has_the_name_is_refused()
    {
        var (set, document) = Single("{\"$type\": \"number\", \"t\": {\"$value\": 1}, \"g\": {\"t\": {\"$value\": 2}}}");

        Refused(set, s => s.Move("t", "g"), TokenErrorKind.DuplicateKey, document).Path.ShouldBe("t");
    }

    [Fact]
    public void Rename_to_the_same_name_and_move_to_the_same_group_change_nothing()
    {
        const string Json = "{\"$type\": \"number\", \"g\": {\"t\": {\"$value\": 1}}}";
        var (set, document) = Single(Json);

        set.Rename("g.t", "t").Applied.ShouldBeTrue();
        set.Move("g.t", "g").Applied.ShouldBeTrue();

        document.ToString().ShouldBe(Json);
        document.Version.ShouldBe(0);
    }

    // The move retypes the token (borders is a border group, and a color is no border, so it breaks), so the alias that
    // names it would stop resolving.
    [Fact]
    public void Move_that_breaks_a_reference_is_refused()
    {
        var (set, document) = Single(
            "{\"colors\": {\"$type\": \"color\", \"red\": {\"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}}, \"borders\": {\"$type\": \"border\"}, "
            + "\"pointed\": {\"$type\": \"color\", \"$value\": \"{colors.red}\"}}");

        var error = Refused(set, s => s.Move("colors.red", "borders"), TokenErrorKind.DependsOnBrokenToken, document);

        error.Message.ShouldContain("'pointed'", Case.Sensitive);
    }

    // Accepted by default (2026-11-30): a move never retypes a token. Into a group with another $type, the moved token or a
    // token inside a moved group would take a new type (and with it every token typed through an alias to it), so the move
    // is refused, even though every token still resolves.
    [Theory]
    [InlineData("{\"a\": {\"$type\": \"number\", \"x\": {\"$value\": 1}}, \"b\": {\"$type\": \"fontWeight\"}}", "a.x", "x")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"g\": {\"x\": {\"$value\": 1}}}, \"b\": {\"$type\": \"fontWeight\"}}", "a.g", "x")]
    public void Move_that_retypes_a_token_is_refused(string json, string path, string retyped)
    {
        var (set, document) = Single(json);

        var error = Refused(set, s => s.Move(path, "b"), TokenErrorKind.TypeMismatch, document);

        error.Message.ShouldContain(retyped, Case.Sensitive);
    }

    // A move that types an untyped token, or keeps every type, is applied.
    [Theory]
    [InlineData("{\"x\": {\"$value\": 1}, \"b\": {\"$type\": \"number\"}}", "x")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"x\": {\"$type\": \"number\", \"$value\": 1}}, \"b\": {\"$type\": \"fontWeight\"}}", "a.x")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"x\": {\"$value\": 1}}, \"b\": {\"$type\": \"number\"}}", "a.x")]
    public void Move_that_types_or_keeps_types_is_applied(string json, string path)
    {
        var (set, _) = Single(json);

        set.Move(path, "b").Error.ShouldBeNull();
    }

    // Accepted by default (2026-11-30): a comment on the lines directly above a moved member goes with it, re-indented.
    [Fact]
    public void A_comment_directly_above_a_moved_member_goes_with_it()
    {
        var (set, document) = Single("{\n  \"$type\": \"number\",\n  \"a\": {\n    \"w\": {\"$value\": 0},\n    // note\n    \"x\": {\"$value\": 1}\n  },\n  \"b\": {\n    \"g\": {\n      \"y\": {\"$value\": 2}\n    }\n  }\n}\n");

        set.Move("a.x", "b.g").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\n  \"$type\": \"number\",\n  \"a\": {\n    \"w\": {\"$value\": 0}\n  },\n  \"b\": {\n    \"g\": {\n      \"y\": {\"$value\": 2},\n      // note\n      \"x\": {\"$value\": 1}\n    }\n  }\n}\n");
    }

    [Fact]
    public void Rename_of_a_root_token_is_refused()
    {
        var (set, document) = Single("{\"g\": {\"$root\": {\"$type\": \"number\", \"$value\": 1}}}");

        Refused(set, s => s.Rename("g.$root", "base"), TokenErrorKind.InvalidRootToken, document);
    }

    // T03.7.3: a failure in the second document leaves the first unchanged too.
    [Fact]
    public void A_failure_in_one_layer_leaves_every_layer_unchanged()
    {
        var set = new TokenSet();
        var bottom = TokenDocument.Load("{\"Enemy\": {\"$type\": \"number\", \"Speed\": {\"$value\": 120}}}");
        var top = TokenDocument.Load("{\"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": \"{Enemy.Speed}\"}}}");
        set.AddLayer(bottom);
        set.AddLayer(top);
        set.LayerCheckForTests = layer => layer == 1
            ? new TokenError(TokenErrorKind.MalformedJson, TokenErrorSeverity.Error, "Enemy.Speed", "Injected.", line: 0, column: 0)
            : null;

        Refused(set, s => s.Rename("Enemy.Speed", "Pace"), TokenErrorKind.MalformedJson, bottom, top);
        set.GetDouble("Boss.Speed").ShouldBe(120);
    }

    [Fact]
    public void Null_arguments_throw_ArgumentNullException()
    {
        var set = new TokenSet();

        Should.Throw<ArgumentNullException>(() => set.Rename(null!, "a")).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => set.Rename("a", null!)).ParamName.ShouldBe("newName");
        Should.Throw<ArgumentNullException>(() => set.Move(null!, "a")).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => set.Move("a", null!)).ParamName.ShouldBe("newParentPath");
    }

    private static TokenEditResult InOwnSet(TokenDocument document, Func<TokenSet, TokenEditResult> edit)
    {
        var set = new TokenSet();
        set.AddLayer(document);
        return edit(set);
    }

    private static (TokenSet Set, TokenDocument Document) Single(string json)
    {
        var set = new TokenSet();
        var document = TokenDocument.Load(json);
        set.AddLayer(document);
        return (set, document);
    }

    // A refused set edit leaves every layer's bytes, tree and version as they were.
    private static TokenError Refused(TokenSet set, Func<TokenSet, TokenEditResult> edit, TokenErrorKind kind, params TokenDocument[] documents)
    {
        var bytes = Array.ConvertAll(documents, d => d.ToUtf8Bytes());
        var roots = Array.ConvertAll(documents, d => d.Root);
        var versions = Array.ConvertAll(documents, d => d.Version);

        var result = edit(set);

        result.Applied.ShouldBeFalse();
        var error = result.Error.ShouldNotBeNull();
        error.Kind.ShouldBe(kind);
        error.Severity.ShouldBe(TokenErrorSeverity.Error);
        for (var i = 0; i < documents.Length; i++)
        {
            documents[i].ToUtf8Bytes().ShouldBe(bytes[i], $"layer {i}: a refused edit leaves the bytes unchanged");
            documents[i].Root.ShouldBeSameAs(roots[i], $"layer {i}");
            documents[i].Version.ShouldBe(versions[i], $"layer {i}");
        }

        return error;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The set's contract from the public API draft (sections 1.3, 2, 3) and object model section 6 (QA on PR #39): layer
/// membership, the read-only layer list, last good values carried across rebuilds, the TokenPath overloads and
/// TryGetInfo, the one rule for IsInError, and edits reaching the set only through Phase 07.
/// </summary>
public sealed class TokenSetContractTests
{
    // S2: the list a caller gets cannot change the set.
    [Fact]
    public void Layers_cannot_be_changed_through_the_returned_list()
    {
        var set = Set("{}");
        var list = (IList<TokenDocument>)set.Layers;

        list.IsReadOnly.ShouldBeTrue();
        Should.Throw<NotSupportedException>(() => list[0] = TokenDocument.Load("{}"));
        set.Layers.ShouldNotBeOfType<TokenDocument[]>();
    }

    // S3, API draft 1.3 "Layer membership": a document belongs to at most one set at a time.
    [Fact]
    public void A_document_in_one_set_cannot_join_another()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}}""");
        var first = new TokenSet();
        first.AddLayer(document);
        var second = new TokenSet();

        Should.Throw<InvalidOperationException>(() => second.AddLayer(document));

        second.Layers.ShouldBeEmpty();
        second.TryGetDouble("a", out _).ShouldBeFalse();
        first.GetDouble("a").ShouldBe(1);
    }

    // S4, object model section 6: a set resolves on AddLayer (and Phase 07's Reload and ApplyPendingChanges); an edit to a
    // document already in a set reaches it through Phase 07 (F07.5). Until then the set keeps the version it resolved,
    // and its errors' lines and columns count in that version's text.
    [Fact]
    public void An_edit_after_AddLayer_reaches_the_set_only_through_Phase_07()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}, "b": {"$value": "{nope}"}}""");
        var set = new TokenSet();
        set.AddLayer(document);
        var column = set.Errors.Single().Column;

        document.SetRawValue("a", "100000").Applied.ShouldBeTrue();

        set.GetDouble("a").ShouldBe(1);
        set.Errors.Single().Column.ShouldBe(column);
        set.Errors.Single().Document.ShouldBeSameAs(document);
    }

    // The documented way to read edits before Phase 07: a copy of the edited document in a new set.
    [Fact]
    public void A_copy_of_an_edited_document_reads_the_edit_in_a_new_set()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}}""");
        var set = new TokenSet();
        set.AddLayer(document);
        document.SetValue("a", 2).Applied.ShouldBeTrue();

        var fresh = new TokenSet();
        fresh.AddLayer(TokenDocument.Load(document.ToUtf8Bytes()));

        fresh.GetDouble("a").ShouldBe(2);
        set.GetDouble("a").ShouldBe(1);
    }

    // S5, object model section 6 and the accessor table: a layer that breaks a token keeps its previous good value for
    // queries, and the error is still listed; a token depending on it keeps its own.
    [Fact]
    public void A_token_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"$type": "number", "a": {"$value": 1}, "boss": {"$value": "{a}"}}""");
        set.AddLayer(TokenDocument.Load("""{"a": {"$value": "x"}}"""));

        set.GetDouble("a").ShouldBe(1);
        set.TryGetInt32("a", out var a).ShouldBeTrue();
        a.ShouldBe(1);
        set.GetSingle("boss").ShouldBe(1f);
        set.GetRaw("a").GetRawText().ShouldBe("1");
        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex)).ShouldBe(
        [
            (TokenErrorKind.DependsOnBrokenToken, (string?)"boss", (int?)0),
            (TokenErrorKind.TypeMismatch, "a", 1),
        ]);
        Info(set, "a").IsInError.ShouldBeTrue();

        // Carried across a further rebuild that leaves the token broken.
        set.AddLayer(TokenDocument.Load("""{"c": {"$value": 3}}"""));
        set.GetDouble("a").ShouldBe(1);
    }

    // A later layer makes a color token a number token in error: the read reports the current token's error, not the
    // type of the value it last had.
    [Fact]
    public void A_broken_number_token_whose_last_good_value_was_a_color_names_its_error()
    {
        var set = Set("""{"a": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""");
        set.AddLayer(TokenDocument.Load("""{"a": {"$type": "number", "$value": "x"}}"""));

        var message = Should.Throw<InvalidOperationException>(() => set.GetDouble("a")).Message;
        message.ShouldContain("TypeMismatch", Case.Sensitive);
        message.ShouldNotContain("'color'", Case.Sensitive);
        set.TryGetDouble("a", out _).ShouldBeFalse();
        set.GetRaw("a").Type.ShouldBe("color");
    }

    // The accessor table: a token in error that never had a good value is still InvalidOperation, and TryGet false.
    [Fact]
    public void A_token_never_good_has_no_last_good_value()
    {
        var set = Set("""{"$type": "number", "a": {"$value": "x"}}""");
        set.AddLayer(TokenDocument.Load("""{"b": {"$value": 2}}"""));

        Should.Throw<InvalidOperationException>(() => set.GetDouble("a"));
        set.TryGetDouble("a", out _).ShouldBeFalse();
    }

    // S6, API draft 1.3: the same reads by TokenPath, and metadata by path.
    [Fact]
    public void Reads_by_TokenPath_match_reads_by_string()
    {
        var set = Set("""{"$type": "number", "g": {"$description": "G", "a": {"$value": 1.5}, "i": {"$value": 3}}}""");

        set.GetDouble(P("g.a")).ShouldBe(1.5);
        set.GetSingle(P("g.a")).ShouldBe(1.5f);
        set.GetInt32(P("g.i")).ShouldBe(3);
        set.GetRaw(P("g.a")).GetRawText().ShouldBe("1.5");
        set.TryGetDouble(P("g.a"), out var d).ShouldBeTrue();
        d.ShouldBe(1.5);
        set.TryGetSingle(P("g.a"), out var f).ShouldBeTrue();
        f.ShouldBe(1.5f);
        set.TryGetInt32(P("g.i"), out var i).ShouldBeTrue();
        i.ShouldBe(3);
        set.TryGetRaw(P("g.a"), out var raw).ShouldBeTrue();
        raw.GetRawText().ShouldBe("1.5");
        set.TryGetInt32(P("g.a"), out _).ShouldBeFalse();
        Should.Throw<KeyNotFoundException>(() => set.GetDouble(default(TokenPath)));
        Should.Throw<KeyNotFoundException>(() => set.GetDouble(P("g")));
    }

    [Fact]
    public void TryGetInfo_finds_a_token_or_a_group()
    {
        var set = Set("""{"$type": "number", "g": {"$description": "G", "a": {"$value": 1.5, "$deprecated": "old"}}}""");

        set.TryGetInfo("g.a", out var token).ShouldBeTrue();
        (token!.Path, token.IsGroup, token.Type, token.DeprecationReason).ShouldBe(("g.a", false, (string?)"number", (string?)"old"));
        set.TryGetInfo(P("g"), out var group).ShouldBeTrue();
        (group!.Path, group.IsGroup, group.Description).ShouldBe(("g", true, (string?)"G"));
        set.TryGetInfo("g.missing", out var missing).ShouldBeFalse();
        missing.ShouldBeNull();
        set.TryGetInfo("", out _).ShouldBeFalse();
        Should.Throw<ArgumentNullException>(() => set.TryGetInfo((string)null!, out _));
    }

    // S7: one rule for tokens and groups: an Error-severity entry of Errors names it; a warning never counts.
    [Fact]
    public void IsInError_is_an_error_entry_naming_the_path()
    {
        var set = Set(
            """{"$type": "number", "a": {"$value": 1, "$ref": "#/x"}, "c": {"$extends": "{c}"}, "w": {"$unknown": 1, "t": {"$value": 2}}}""",
            """{"a": {"$value": 5}}""");

        set.GetDouble("a").ShouldBe(5);
        Info(set, "a").IsInError.ShouldBeTrue();
        Info(set, "c").IsInError.ShouldBeTrue();
        Info(set, "w").IsInError.ShouldBeFalse();
        Info(set, "w.t").IsInError.ShouldBeFalse();
    }

    [Theory]
    [InlineData("2147483647", 2147483647)]
    [InlineData("-2147483648", -2147483648)]
    public void GetInt32_reads_the_int_bounds(string lexeme, int expected) =>
        Set("""{"n": {"$type": "number", "$value": """ + lexeme + "}}").GetInt32("n").ShouldBe(expected);

    [Theory]
    [InlineData("2147483648")]
    [InlineData("-2147483649")]
    [InlineData("2147483647.5")]
    public void GetInt32_past_the_int_bounds_is_a_FormatException(string lexeme)
    {
        var set = Set("""{"n": {"$type": "number", "$value": """ + lexeme + "}}");

        Should.Throw<FormatException>(() => set.GetInt32("n"));
        set.TryGetInt32("n", out _).ShouldBeFalse();
    }

    // Just below the midpoint between float.MaxValue and 2^128 rounds to float.MaxValue; the midpoint rounds to even,
    // which is past the range.
    [Theory]
    [InlineData("3.4028234663852886e38", true)]
    [InlineData("3.4028235677973362e38", true)]
    [InlineData("-3.4028235677973362e38", true)]
    [InlineData("3.4028235677973366e38", false)]
    [InlineData("-3.4028235677973366e38", false)]
    public void GetSingle_at_the_float_bounds(string lexeme, bool fits)
    {
        var set = Set("""{"n": {"$type": "number", "$value": """ + lexeme + "}}");

        if (fits)
        {
            Math.Abs(set.GetSingle("n")).ShouldBe(float.MaxValue);
            set.TryGetSingle("n", out _).ShouldBeTrue();
        }
        else
        {
            Should.Throw<FormatException>(() => set.GetSingle("n"));
            set.TryGetSingle("n", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void An_extends_cycle_across_layers_is_reported_in_each_layer()
    {
        var set = Set("""{"a": {"$extends": "{b}"}, "b": {}}""", """{"b": {"$extends": "{a}"}}""");

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex)).ShouldBe(
        [
            (TokenErrorKind.CircularExtends, (string?)"a", (int?)0),
            (TokenErrorKind.CircularExtends, "b", 1),
        ]);
    }

    [Fact]
    public void An_alias_cycle_across_layers_is_reported_in_each_layer()
    {
        var set = Set("""{"$type": "number", "x": {"$value": "{y}"}}""", """{"y": {"$value": "{x}"}}""");

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex)).ShouldBe(
        [
            (TokenErrorKind.CircularAlias, (string?)"x", (int?)0),
            (TokenErrorKind.CircularAlias, "y", 1),
        ]);
    }

    [Fact]
    public void A_ref_cycle_across_layers_is_reported_in_each_layer()
    {
        var set = Set("""{"$type": "number", "p": {"$ref": "#/q"}}""", """{"q": {"$ref": "#/p"}}""");

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex)).ShouldBe(
        [
            (TokenErrorKind.CircularAlias, (string?)"p", (int?)0),
            (TokenErrorKind.CircularAlias, "q", 1),
        ]);
    }

    // Owner question 1 (phase-02-read.md): a later object with no $value is a group (spec 6.1) and replaces the token.
    [Fact]
    public void A_later_object_with_no_value_replaces_a_token_with_a_group()
    {
        var set = Set("""{"$type": "number", "a": {"$value": 1}}""", """{"a": {"$description": "now a group"}}""");

        set.Errors.ShouldBeEmpty();
        Should.Throw<KeyNotFoundException>(() => set.GetDouble("a")).Message.ShouldContain("group", Case.Sensitive);
        Info(set, "a").IsGroup.ShouldBeTrue();
        Info(set, "a").Description.ShouldBe("now a group");
    }

    [Fact]
    public void An_empty_set_or_an_unreadable_layer_lists_nothing()
    {
        new TokenSet().GetTokens().ShouldBeEmpty();
        new TokenSet().Errors.ShouldBeEmpty();

        var set = Set("{\"a\": ");
        set.GetTokens().ShouldBeEmpty();
        set.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.MalformedJson]);
    }

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue(text);
        return path;
    }
}

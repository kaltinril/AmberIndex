using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Override layers (T02.8.1, T02.8.2), merged as the DTCG Resolver Module 2025.10 defines (D-05): in order, the most
/// recent occurrence wins (§6.2), the merged result behaves as one source, so a later layer may add paths, and aliases
/// resolve only after the merge (§6.3). Where the module is silent, the owner's answers (question 14, 25): a later
/// layer replaces a token whole, group properties are later-wins one by one, and <c>$extends</c> applies after the merge.
/// </summary>
public sealed class TokenSetLayerTests
{
    private const string Base = """
        {"Enemy": {"$type": "number", "$description": "Enemies", "Speed": {"$value": 120}, "Spread": {"$value": 1.5},
         "Boss": {"$value": "{Enemy.Speed}"}, "Fast": {"$value": "{Enemy.Speed}", "$description": "twice"}}}
        """;

    [Fact]
    public void Resolver_6_2_LaterLayerWinsByPath_and_adds_new_paths()
    {
        var set = Set(Base, """{"Enemy": {"Speed": {"$value": 140}, "Armor": {"$value": 3}}}""");

        set.Errors.ShouldBeEmpty();
        set.GetDouble("Enemy.Speed").ShouldBe(140);
        set.GetDouble("Enemy.Spread").ShouldBe(1.5);
        set.GetDouble("Enemy.Armor").ShouldBe(3);
        set.Layers.Count.ShouldBe(2);
    }

    // Resolver §6.3: aliases resolve after the merge, so the base's alias follows the override.
    [Fact]
    public void Resolver_6_3_BaseAliasFollowsOverride()
    {
        var set = Set(Base, """{"Enemy": {"Speed": {"$value": 140}}}""");

        set.GetDouble("Enemy.Boss").ShouldBe(140);
    }

    // Question 14: a later layer's token replaces the earlier one whole, so it may change $type, and members it does not
    // set are not kept from the earlier layer.
    [Fact]
    public void A_later_token_replaces_the_earlier_whole()
    {
        var set = Set(Base, """{"Enemy": {"Fast": {"$value": 9}, "Spread": {"$type": "dimension", "$value": {"value": 2, "unit": "px"}}}}""");

        set.GetDouble("Enemy.Fast").ShouldBe(9);
        Info(set, "Enemy.Fast").Description.ShouldBeNull();
        Info(set, "Enemy.Spread").Type.ShouldBe("dimension");
        set.TryGetDouble("Enemy.Spread", out _).ShouldBeFalse();
        set.GetRaw("Enemy.Spread").GetRawText().ShouldBe("{\"value\": 2, \"unit\": \"px\"}");
    }

    // Question 14: group $type, $description and $deprecated are later-wins one property at a time.
    [Fact]
    public void Group_properties_are_later_wins_one_by_one()
    {
        var set = Set(Base, """{"Enemy": {"$deprecated": "use Foes", "New": {"$value": 1}}}""");

        var group = Info(set, "Enemy");
        group.IsGroup.ShouldBeTrue();
        group.Description.ShouldBe("Enemies");
        group.IsDeprecated.ShouldBeTrue();
        group.DeprecationReason.ShouldBe("use Foes");
        group.Type.ShouldBe("number");
        Info(set, "Enemy.Speed").IsDeprecated.ShouldBeTrue();
        set.GetDouble("Enemy.New").ShouldBe(1);
    }

    // Question 25: $extends applies after the merge, so an extending group sees tokens a later layer adds to its target.
    [Fact]
    public void Extends_applies_after_the_merge()
    {
        var set = Set(
            """{"$type": "number", "base": {"a": {"$value": 1}}, "ext": {"$extends": "{base}"}}""",
            """{"base": {"b": {"$value": 2}}}""");

        set.Errors.ShouldBeEmpty();
        set.GetDouble("ext.a").ShouldBe(1);
        set.GetDouble("ext.b").ShouldBe(2);
    }

    // An alias may name a token another layer defines; resolution needs the merge.
    [Fact]
    public void An_alias_may_name_a_token_of_another_layer()
    {
        var set = Set("""{"a": {"$value": "{b}"}}""", """{"b": {"$type": "number", "$value": 5}}""");

        set.Errors.ShouldBeEmpty();
        set.GetDouble("a").ShouldBe(5);
    }

    // Resolver §6.2 is per path, so a later layer's group replaces an earlier token whole, and a later token an earlier
    // group (an owner question, phase-02-read.md).
    [Fact]
    public void A_later_layer_replaces_a_token_with_a_group_and_a_group_with_a_token()
    {
        var set = Set(
            """{"$type": "number", "a": {"$value": 1}, "g": {"x": {"$value": 2}}}""",
            """{"a": {"y": {"$value": 3}}, "g": {"$value": 4}}""");

        set.Errors.ShouldBeEmpty();
        set.GetDouble("a.y").ShouldBe(3);
        set.GetDouble("g").ShouldBe(4);
        set.TryGetDouble("g.x", out _).ShouldBeFalse();
        Should.Throw<KeyNotFoundException>(() => set.GetDouble("a"));
    }

    // A group's $extends is later-wins like its other properties (an owner question, phase-02-read.md).
    [Fact]
    public void A_later_layer_s_extends_replaces_the_earlier_one()
    {
        var set = Set(
            """{"$type": "number", "b1": {"p": {"$value": 1}}, "b2": {"q": {"$value": 2}}, "ext": {"$extends": "{b1}"}}""",
            """{"ext": {"$extends": "{b2}"}}""");

        set.Errors.ShouldBeEmpty();
        set.GetDouble("ext.q").ShouldBe(2);
        set.TryGetDouble("ext.p", out _).ShouldBeFalse();
    }

    // A finding sits in the layer whose text it points at: a group $type written in layer 0 types a token layer 1 adds.
    [Fact]
    public void A_finding_is_positioned_in_the_layer_holding_what_it_quotes()
    {
        var set = Set("""{"g": {"$type": "vendor", "a": {"$value": 1}}}""", "{\n\"g\": {\"b\": {\"$value\": 2}}}");

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.UnknownType, (string?)"g.a", (int?)0, 1, 17),
            (TokenErrorKind.UnknownType, "g.b", 0, 1, 17),
        ]);
    }

    // Problems are listed with the layer and the document they are in; line and column count in that document.
    [Fact]
    public void Errors_carry_their_layer_and_document()
    {
        var first = TokenDocument.Load("{\"t\": {\"$value\": 1}, \"c\": 1}");
        var second = TokenDocument.Load("{\n  \"u\": {\"$value\": \"{nope}\"}}");
        var set = new TokenSet();
        set.AddLayer(first);
        set.AddLayer(second);

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex, e.Document, e.Line)).ShouldBe(
        [
            (TokenErrorKind.MissingType, (string?)"t", (int?)0, (TokenDocument?)first, 1),
            (TokenErrorKind.InvalidMember, "", 0, first, 1),
            (TokenErrorKind.MissingAliasTarget, "u", 1, second, 2),
        ]);
        first.Errors.Single().LayerIndex.ShouldBeNull();
    }

    // A document that cannot be read lists its error and adds no tokens; the rest still resolve.
    [Fact]
    public void A_layer_that_cannot_be_read_adds_nothing()
    {
        var set = Set("""{"$type": "number", "a": {"$value": 1}}""", "{\"a\": ");

        set.GetDouble("a").ShouldBe(1);
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.MalformedJson, (int?)1)]);
    }

    [Fact]
    public void A_document_is_added_once()
    {
        var document = TokenDocument.Load("{}");
        var set = new TokenSet();
        set.AddLayer(document);

        Should.Throw<ArgumentException>(() => set.AddLayer(document));
        Should.Throw<ArgumentNullException>(() => set.AddLayer(null!));
    }

    internal static TokenSet Set(params string[] layers)
    {
        var set = new TokenSet();
        foreach (var layer in layers)
        {
            set.AddLayer(TokenDocument.Load(layer));
        }

        return set;
    }

    internal static TokenInfo Info(TokenSet set, string path) => set.GetTokens().Single(t => t.Path == path);
}

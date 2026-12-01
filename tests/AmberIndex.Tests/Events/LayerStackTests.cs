using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.4 layer stack changes (design: Requirement 7; Resolver Module §6.2, §6.3; D-05; public API draft 1.3): every change
/// re-merges the layers and then re-resolves, so an alias in the base that now resolves through another layer is reported
/// too; one call is one atomic change with one event, and a change that alters nothing raises nothing.
/// </summary>
public sealed class LayerStackTests
{
    private const string Base = """{"$type": "number", "Enemy": {"Speed": {"$value": 120}, "Boss": {"$value": "{Enemy.Speed}"}, "Armor": {"$value": 2}}}""";
    private const string Hard = """{"Enemy": {"Speed": {"$value": 160}}}""";

    [Fact]
    public void Adding_a_layer_raises_exactly_the_overridden_paths_and_the_aliases_through_them()
    {
        var (tokens, _) = Stack(Base);
        var events = Record(tokens);

        tokens.AddLayer(TokenDocument.Load(Hard));

        events.ShouldBe([["Enemy.Speed 120->160", "Enemy.Boss 120->160"]]);
    }

    [Fact]
    public void Removing_a_layer_raises_them_back_and_frees_the_document()
    {
        var hard = TokenDocument.Load(Hard);
        var (tokens, _) = Stack(Base);
        tokens.AddLayer(hard);
        var events = Record(tokens);

        tokens.RemoveLayer(1);

        events.ShouldBe([["Enemy.Speed 160->120", "Enemy.Boss 160->120"]]);
        tokens.Layers.Count.ShouldBe(1);
        new TokenSet().AddLayer(hard);
    }

    [Fact]
    public void Replacing_the_whole_stack_raises_one_combined_event()
    {
        var (tokens, documents) = Stack(Base, Hard);
        var events = Record(tokens);
        var easy = TokenDocument.Load("""{"Enemy": {"Armor": {"$value": 1}}}""");

        tokens.SetLayers([documents[0], easy]);

        events.ShouldBe([["Enemy.Speed 160->120", "Enemy.Boss 160->120", "Enemy.Armor 2->1"]]);
        tokens.Layers.ShouldBe([documents[0], easy]);
        new TokenSet().AddLayer(documents[1]);
        Should.Throw<InvalidOperationException>(() => new TokenSet().AddLayer(easy));
    }

    [Fact]
    public void Reordering_layers_raises_what_changed()
    {
        var (tokens, documents) = Stack(Base, Hard);
        var events = Record(tokens);

        tokens.MoveLayer(1, 0);

        events.ShouldBe([["Enemy.Speed 160->120", "Enemy.Boss 160->120"]]);
        tokens.Layers.ShouldBe([documents[1], documents[0]]);
    }

    [Fact]
    public void A_stack_change_that_alters_nothing_raises_nothing()
    {
        var (tokens, documents) = Stack(Base, """{"Other": {"$type": "number", "x": {"$value": 1}}}""");
        var events = Record(tokens);
        var errors = 0;
        tokens.ErrorsChanged += _ => errors++;

        tokens.MoveLayer(0, 1);
        tokens.SetLayers([documents[1], documents[0]]);

        events.ShouldBeEmpty();
        errors.ShouldBe(0);
    }

    // A layer's errors leave with it, and its read failure travels with its document.
    [Fact]
    public void Errors_follow_the_layers()
    {
        var (tokens, documents) = Stack(Base, """{"Enemy": {"Bad": {"$value": "x"}}}""");
        var reported = new List<IReadOnlyList<TokenError>>();
        tokens.ErrorsChanged += e => reported.Add(e.Errors);

        tokens.MoveLayer(1, 0);
        tokens.Errors.Single().LayerIndex.ShouldBe(0);
        tokens.RemoveLayer(0);

        reported.Count.ShouldBe(2);
        reported[1].ShouldBeEmpty();
        documents[1].Errors.ShouldBeEmpty();
    }

    [Fact]
    public void A_handle_follows_the_stack()
    {
        var (tokens, documents) = Stack(Base);
        var boss = tokens.Single("Enemy.Boss");
        var changes = new List<(float, float)>();
        boss.Changed += (old, now) => changes.Add((old, now));

        tokens.SetLayers([documents[0], TokenDocument.Load(Hard)]);
        tokens.RemoveLayer(1);

        changes.ShouldBe([(120f, 160f), (160f, 120f)]);
    }

    // Programmer errors throw and leave the set unchanged.
    [Fact]
    public void A_bad_stack_change_throws_and_changes_nothing()
    {
        var (tokens, documents) = Stack(Base, Hard);
        var elsewhere = TokenDocument.Load("{}");
        new TokenSet().AddLayer(elsewhere);

        Should.Throw<ArgumentOutOfRangeException>(() => tokens.RemoveLayer(2));
        Should.Throw<ArgumentOutOfRangeException>(() => tokens.MoveLayer(0, 2));
        Should.Throw<ArgumentOutOfRangeException>(() => tokens.MoveLayer(-1, 0));
        Should.Throw<ArgumentNullException>(() => tokens.SetLayers(null!));
        Should.Throw<ArgumentNullException>(() => tokens.SetLayers([documents[0], null!]));
        Should.Throw<ArgumentException>(() => tokens.SetLayers([documents[0], documents[0]]));
        Should.Throw<InvalidOperationException>(() => tokens.SetLayers([documents[0], elsewhere]));

        tokens.Layers.ShouldBe(documents);
        tokens.GetDouble("Enemy.Speed").ShouldBe(160);
        Should.Throw<InvalidOperationException>(() => new TokenSet().AddLayer(documents[1]));
    }

    private static (TokenSet Tokens, TokenDocument[] Documents) Stack(params string[] layers)
    {
        var set = new TokenSet();
        var documents = layers.Select(l => TokenDocument.Load(l)).ToArray();
        foreach (var document in documents)
        {
            set.AddLayer(document);
        }

        return (set, documents);
    }

    private static List<List<string>> Record(TokenSet tokens)
    {
        var events = new List<List<string>>();
        tokens.Changed += e => events.Add(e.Changes.Select(c => $"{c.Path} {c.OldValue?.Number}->{c.NewValue?.Number}").ToList());
        return events;
    }
}

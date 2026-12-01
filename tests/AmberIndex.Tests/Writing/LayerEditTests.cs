using System;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Edits to a document that is a layer of a <see cref="TokenSet"/> (T03.6.1; public API draft, section 3: the
/// dangling-reference check covers the whole set the document belongs to, evaluated at apply time): the edit is checked
/// against the set's layers merged, at their current versions, so an alias from another layer counts, and a type or a
/// target another layer supplies is found there.
/// </summary>
public sealed class LayerEditTests
{
    private const string Base = "{\"Enemy\": {\"$type\": \"number\", \"Speed\": {\"$value\": 120}}}";

    [Fact]
    public void Deleting_a_token_another_layer_aliases_is_refused()
    {
        var (bottom, _) = Layers(Base, "{\"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": \"{Enemy.Speed}\"}}}");

        var error = EditAssert.Refused(bottom, d => d.Delete("Enemy.Speed"), TokenErrorKind.MissingAliasTarget);

        error.Path.ShouldBe("Enemy.Speed");
        error.Message.ShouldContain("'Boss.Speed'", Case.Sensitive);
    }

    [Fact]
    public void Deleting_a_token_a_later_layer_still_defines_is_applied()
    {
        var (bottom, _) = Layers(Base, "{\"Enemy\": {\"Speed\": {\"$value\": 150}}, \"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": \"{Enemy.Speed}\"}}}");

        bottom.Delete("Enemy.Speed").Error.ShouldBeNull();
    }

    [Fact]
    public void Deleting_a_token_from_a_standalone_document_checks_that_document_alone()
    {
        var document = TokenDocument.Load(Base);

        document.Delete("Enemy.Speed").Error.ShouldBeNull();
    }

    [Fact]
    public void Alias_to_a_token_another_layer_defines_is_applied()
    {
        var (_, top) = Layers(Base, "{\"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": 1}}}");

        top.SetAlias("Boss.Speed", "Enemy.Speed").Error.ShouldBeNull();

        top.ToString().ShouldBe("{\"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": \"{Enemy.Speed}\"}}}");
    }

    // An override layer usually writes no $type: the token takes the group's $type from the layer below (D-05).
    [Theory]
    [InlineData("number", true)]
    [InlineData("color", false)]
    public void Number_on_an_override_typed_by_another_layer_follows_that_type(string type, bool applies)
    {
        var (_, top) = Layers("{\"Enemy\": {\"$type\": \"" + type + "\", \"Speed\": {\"$value\": 120}}}", "{\"Enemy\": {\"Speed\": {\"$value\": 150}}}");

        if (applies)
        {
            top.SetValue("Enemy.Speed", 160).Error.ShouldBeNull();
            top.ToString().ShouldBe("{\"Enemy\": {\"Speed\": {\"$value\": 160}}}");
        }
        else
        {
            EditAssert.Refused(top, d => d.SetValue("Enemy.Speed", 160), TokenErrorKind.TypeMismatch).Path.ShouldBe("Enemy.Speed");
        }
    }

    // A later layer's group $type wins over an earlier one's (D-05), so the token in the base takes it.
    [Fact]
    public void Number_on_a_base_token_whose_group_type_a_later_layer_overrides_is_refused()
    {
        var (bottom, _) = Layers(Base, "{\"Enemy\": {\"$type\": \"color\"}}");

        EditAssert.Refused(bottom, d => d.SetValue("Enemy.Speed", 160), TokenErrorKind.TypeMismatch).Path.ShouldBe("Enemy.Speed");
    }

    // The per-frame edit stays cheap in a set: with no $extends on the token's path in any layer, the layers' written
    // groups type it, and the set's layers are not resolved (resolving 400 groups that each inherit 400 tokens allocates
    // far more than the budget).
    [Fact]
    public void Number_on_an_override_literal_does_not_resolve_the_layers()
    {
        var json = new System.Text.StringBuilder("{\"base\": {\"$type\": \"number\"");
        for (var i = 0; i < 400; i++)
        {
            json.Append(", \"t").Append(i).Append("\": {\"$value\": 1}");
        }

        json.Append("}, \"g\": {\"$type\": \"number\", \"inner\": {\"t\": {\"$value\": 1}}}");
        for (var i = 0; i < 400; i++)
        {
            json.Append(", \"e").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var text = json.Append('}').ToString();
        var (_, top) = Layers(text, "{\"g\": {\"inner\": {\"t\": {\"$value\": 5}}}}");
        top.SetValue("g.inner.t", 6).Applied.ShouldBeTrue();

#if NET
        // Since F07.5 an applied edit refreshes the live set once (one resolve of the layers, its price for current queries,
        // handles and events); the edit's own checks still resolve nothing, so the edit costs at most about one resolve.
        var resolveStart = GC.GetAllocatedBytesForCurrentThread();
        Layers(text, "{\"g\": {\"inner\": {\"t\": {\"$value\": 6}}}}");
        var oneResolve = GC.GetAllocatedBytesForCurrentThread() - resolveStart;

        var before = GC.GetAllocatedBytesForCurrentThread();
        top.SetValue("g.inner.t", 7).Applied.ShouldBeTrue();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan((oneResolve * 3 / 2) + (4L << 20), $"{allocated} bytes for an edit to a small layer over a {text.Length}-character base; one resolve of the layers is {oneResolve}");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    // QA A: a number over an alias retypes the inherited copy x.t in another layer (x is a color group there, and a number
    // is no color, so x.t breaks since F10.3), so r, which names x.t, would stop resolving; the $extends that matters is in
    // the other layer.
    [Fact]
    public void Number_over_an_alias_that_another_layer_inherits_is_checked_against_the_set()
    {
        var (bottom, _) = Layers(
            "{\"n\":{\"$type\":\"number\",\"$value\":1},\"base\":{\"$type\":\"number\",\"t\":{\"$value\":\"{n}\"}}}",
            "{\"x\":{\"$type\":\"color\",\"$extends\":\"{base}\"},\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"}}");

        var error = EditAssert.Refused(bottom, d => d.SetValue("base.t", 5), TokenErrorKind.DependsOnBrokenToken);

        error.Message.ShouldContain("'r'", Case.Sensitive);
    }

    // QA A: SetValue and SetRawValue agree on a token whose old value is not a number, with or without $extends.
    [Fact]
    public void Number_over_a_value_that_is_not_a_number_is_checked_like_a_raw_value()
    {
        const string Json = "{\"$type\":\"number\",\"c\":{\"$type\":\"custom\",\"$value\":\"{d}\"},\"d\":{\"$type\":\"number\",\"$value\":{\"x\":1}}}";

        var raw = EditAssert.Refused(TokenDocument.Load(Json), d => d.SetRawValue("d", "5"), TokenErrorKind.TypeMismatch);
        var number = EditAssert.Refused(TokenDocument.Load(Json), d => d.SetValue("d", 5), TokenErrorKind.TypeMismatch);

        number.Kind.ShouldBe(raw.Kind);
    }

    // QA B: edits to two layers of one set are checked one at a time, so a delete in one layer and an alias to the deleted
    // token added in another cannot both pass against each other's old text.
    [Fact]
    public void Edits_to_two_layers_of_one_set_are_checked_one_at_a_time()
    {
        const int Rounds = 400;
        var layers = new (TokenDocument Bottom, TokenDocument Top)[Rounds];
        for (var i = 0; i < Rounds; i++)
        {
            layers[i] = Layers("{\"t\":{\"$type\":\"number\",\"$value\":1}}", "{\"$type\":\"number\",\"u\":{\"$value\":2}}");
        }

        var deleted = new bool[Rounds];
        var added = new bool[Rounds];
        using var barrier = new System.Threading.Barrier(2);
        var deleting = new System.Threading.Thread(() =>
        {
            for (var i = 0; i < Rounds; i++)
            {
                barrier.SignalAndWait();
                deleted[i] = layers[i].Bottom.Delete("t").Applied;
            }
        });
        var adding = new System.Threading.Thread(() =>
        {
            for (var i = 0; i < Rounds; i++)
            {
                barrier.SignalAndWait();
                added[i] = layers[i].Top.AddToken("r", "number", "\"{t}\"", null).Applied;
            }
        });

        deleting.Start();
        adding.Start();
        deleting.Join();
        adding.Join();

        for (var i = 0; i < Rounds; i++)
        {
            (deleted[i] ^ added[i]).ShouldBeTrue($"round {i}: exactly one of the delete and the alias applies (delete {deleted[i]}, alias {added[i]})");
        }
    }

    // Both documents are layers of one set, bottom first.
    private static (TokenDocument Bottom, TokenDocument Top) Layers(string bottom, string top)
    {
        var set = new TokenSet();
        var (first, second) = (TokenDocument.Load(bottom), TokenDocument.Load(top));
        set.AddLayer(first);
        set.AddLayer(second);
        return (first, second);
    }
}

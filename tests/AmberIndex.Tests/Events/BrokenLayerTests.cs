using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// A layer whose new content cannot be read as JSON (design: "if a reload breaks a token (bad JSON ...) handles keep their
/// last good value"; QA on PR #46, B1): the set keeps resolving that layer's last parsed content, so its tokens keep their
/// values, in error, while the document holds the new bytes (they save back) and <c>MalformedJson</c> is listed. Nothing
/// falls through to a lower layer, and nothing is removed and added again.
/// </summary>
public sealed class BrokenLayerTests
{
    private const string Base = """{"$type": "number", "a": {"$value": 1}}""";
    private const string Override = """{"a": {"$value": 2}}""";

    [Fact]
    public void Bad_json_in_an_override_keeps_its_values_in_error()
    {
        var (tokens, documents) = Stack(Base, Override);
        var h = tokens.Single("a");
        var log = Record(tokens, h);

        tokens.Reload(1, "{\"a\": ");

        h.Value.ShouldBe(2f);
        h.State.IsInError.ShouldBeTrue();
        h.State.Error!.Kind.ShouldBe(TokenErrorKind.MalformedJson);
        h.State.Error.ShouldBeSameAs(tokens.Errors.Single());
        tokens.Errors.Single().LayerIndex.ShouldBe(1);
        tokens.GetDouble("a").ShouldBe(2);
        documents[1].ToString().ShouldBe("{\"a\": ");
        log.ShouldBe(["errors 1"]);
        tokens.TryGetInfo("a", out var info).ShouldBeTrue();
        info!.IsInError.ShouldBeTrue();
    }

    [Fact]
    public void Fixing_it_with_the_same_content_raises_no_change()
    {
        var (tokens, _) = Stack(Base, Override);
        var h = tokens.Single("a");
        tokens.Reload(1, "{\"a\": ");
        var log = Record(tokens, h);

        tokens.Reload(1, Override);

        log.ShouldBe(["errors 0"]);
        h.State.IsInError.ShouldBeFalse();
    }

    [Fact]
    public void A_single_layer_does_not_churn()
    {
        var (tokens, _) = Stack(Base);
        var h = tokens.Single("a");
        var log = Record(tokens, h);

        tokens.Reload(0, "{\"a\": ");
        tokens.Reload(0, Base);

        log.ShouldBe(["errors 1", "errors 0"]);
        h.Value.ShouldBe(1f);
    }

    // The same through ApplyPendingChanges, with a file still being written.
    [Fact]
    public void Half_written_content_through_the_apply_keeps_values()
    {
        var (tokens, documents) = Stack(Base, Override);
        var h = tokens.Single("a");
        var content = "{\"a\": ";
        var source = tokens.Watch(documents[1], () => new MemoryStream(Encoding.UTF8.GetBytes(content)));
        var log = Record(tokens, h);

        tokens.Flag(source);
        tokens.ApplyPendingChanges();
        (h.Value, h.State.IsInError).ShouldBe((2f, true));

        content = """{"a": {"$value": 3}}""";
        tokens.Flag(source);
        tokens.ApplyPendingChanges();

        log.ShouldBe(["errors 1", "set a", "handle 2->3", "errors 0"]);
    }

    // A layer that was never read has no last good content: nothing to keep.
    [Fact]
    public void A_layer_unreadable_from_the_start_adds_nothing()
    {
        var (tokens, _) = Stack(Base, "{\"a\": ");

        tokens.GetDouble("a").ShouldBe(1);
        tokens.Errors.Single().Kind.ShouldBe(TokenErrorKind.MalformedJson);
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

    private static List<string> Record(TokenSet tokens, SingleTokenHandle handle)
    {
        var log = new List<string>();
        tokens.Changed += e => log.Add("set " + string.Join(",", e.Changes.Select(c => c.Path)));
        handle.Changed += (old, now) => log.Add($"handle {old}->{now}");
        tokens.ErrorsChanged += e => log.Add("errors " + e.Errors.Count);
        return log;
    }
}

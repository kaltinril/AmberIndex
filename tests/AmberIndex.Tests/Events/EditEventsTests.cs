using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.5 in-process edits (design: Requirement 5; public API draft 4, "edits on a document in a set" are writers): an
/// applied edit to a document in a live set updates the set at once and raises the same events a reload with the edited
/// bytes would; a refused or no-op edit raises nothing.
/// </summary>
public sealed class EditEventsTests
{
    private const string Json = """{"$type": "number", "a": {"$value": 1}, "b": {"$value": "{a}"}, "c": {"$value": 3}}""";

    [Fact]
    public void An_edit_raises_what_a_reload_with_the_edited_bytes_raises()
    {
        var (edited, document) = Set(Json);
        var (reloaded, _) = Set(Json);
        var editLog = Record(edited);
        var reloadLog = Record(reloaded);

        document.SetValue("a", 2).Applied.ShouldBeTrue();
        reloaded.Reload(0, System.Text.Encoding.UTF8.GetString(document.ToUtf8Bytes()));

        editLog.ShouldBe(["set a 1->2, b 1->2", "handle a 1->2"]);
        editLog.ShouldBe(reloadLog);
        edited.GetDouble("b").ShouldBe(2);
    }

    // The set-wide event and the typed handle agree when an edit changes what an alias inside a composite resolves to
    // (QA on the release candidate, finding 1).
    [Fact]
    public void An_edit_to_a_token_a_composite_refers_to_changes_the_composite()
    {
        var (tokens, document) = Set("""{"lh": {"$type": "number", "$value": 1.5}, "t": {"$type": "typography", "$value": {"fontFamily": "Arial", "fontSize": {"value": 16, "unit": "px"}, "fontWeight": 400, "letterSpacing": {"value": 0, "unit": "px"}, "lineHeight": "{lh}"}}}""");
        var handle = tokens.Typography("t");
        var handleEvents = 0;
        handle.Changed += (_, _) => handleEvents++;
        var paths = new List<string>();
        tokens.Changed += e => paths.AddRange(e.Changes.Select(c => c.Path));

        document.SetValue("lh", 2.0).Applied.ShouldBeTrue();

        paths.ShouldBe(["lh", "t"]);
        handleEvents.ShouldBe(1);
        handle.Value.LineHeight.ShouldBe(2);
    }

    // A raw handle compares by the set diff's rule, so the two channels agree both ways: an alias inside a composite that
    // resolves to another value changes both, and members written in another order change neither (PR #50 review).
    [Fact]
    public void Raw_handles_and_the_set_event_agree()
    {
        var (tokens, document) = Set("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}, "s": {"$type": "shadow", "$value": {"color": "{c}", "offsetX": {"value": 1, "unit": "px"}, "offsetY": {"value": 1, "unit": "px"}, "blur": {"value": 1, "unit": "px"}, "spread": {"value": 0, "unit": "px"}}}, "t": {"$type": "dimension", "$value": {"value": 1, "unit": "px"}}}""");
        var fired = new List<string>();
        tokens.Raw("s").Changed += (_, _) => fired.Add("raw s");
        tokens.Raw("t").Changed += (_, _) => fired.Add("raw t");
        tokens.Changed += e => fired.AddRange(e.Changes.Select(c => "set " + c.Path));

        document.SetRawValue("c", """{"colorSpace": "srgb", "components": [0, 1, 0]}""").Applied.ShouldBeTrue();
        fired.ShouldBe(["set c", "set s", "raw s"]);

        fired.Clear();
        document.SetRawValue("t", """{"unit": "px", "value": 1}""").Applied.ShouldBeTrue();
        fired.ShouldBeEmpty();
    }

    [Fact]
    public void Structural_edits_add_and_remove_paths()
    {
        var (tokens, document) = Set(Json);
        var c = tokens.Int32("c");
        var log = Record(tokens);

        document.AddToken("d", null, "4", null).Applied.ShouldBeTrue();
        document.Delete("c").Applied.ShouldBeTrue();

        log.ShouldBe(["set d ->4", "set c 3->"]);
        tokens.GetDouble("d").ShouldBe(4);
        c.Value.ShouldBe(3);
        c.State.Error!.Kind.ShouldBe(TokenErrorKind.PathNotFound);
    }

    [Fact]
    public void A_refused_or_unchanged_edit_raises_nothing()
    {
        var (tokens, document) = Set(Json);
        var log = Record(tokens);
        var errors = 0;
        tokens.ErrorsChanged += _ => errors++;

        document.SetRawValue("a", "\"text\"").Applied.ShouldBeFalse();
        document.SetValue("a", 1).Applied.ShouldBeTrue();

        log.ShouldBeEmpty();
        errors.ShouldBe(0);
        document.Version.ShouldBe(0);
    }

    // T07.5.1 with F03.7: a rename raises the new path added and the old one removed, in one event; a handle to the old path
    // keeps its last good value with PathNotFound.
    [Fact]
    public void A_rename_raises_removal_and_addition_once()
    {
        var (tokens, _) = Set(Json);
        var c = tokens.Int32("c");
        var events = new List<string>();
        tokens.Changed += e => events.Add(string.Join(", ", e.Changes.Select(x => x.Path + " " + x.Kind)));

        tokens.Rename("c", "d").Applied.ShouldBeTrue();

        events.ShouldBe(["d Added, c Removed"]);
        c.Value.ShouldBe(3);
        c.State.Error!.Kind.ShouldBe(TokenErrorKind.PathNotFound);
        tokens.GetDouble("d").ShouldBe(3);
    }

    // A document that left the set no longer updates it.
    [Fact]
    public void A_removed_document_s_edits_do_not_reach_the_set()
    {
        var (tokens, document) = Set(Json);
        tokens.AddLayer(TokenDocument.Load("""{"z": {"$type": "number", "$value": 0}}"""));
        tokens.RemoveLayer(0);
        var log = Record(tokens);

        document.SetValue("a", 5).Applied.ShouldBeTrue();

        log.ShouldBeEmpty();
        tokens.TryGetDouble("a", out _).ShouldBeFalse();
    }

    // A handler may edit the document again: the edit lock is released before the set's events fire.
    [Fact]
    public void A_handler_may_edit_the_document()
    {
        var (tokens, document) = Set(Json);
        var seen = new List<double>();
        tokens.Changed += _ =>
        {
            seen.Add(tokens.GetDouble("a"));
            if (seen.Count == 1)
            {
                document.SetValue("a", 3).Applied.ShouldBeTrue();
            }
        };

        document.SetValue("a", 2);

        seen.ShouldBe([2, 3]);
    }

    // QA on PR #46, S5: an edit and a reload of the same document on two threads never deadlock, because an edit tells the
    // set only after it released the document lock, while a reload takes the set lock and then the document lock.
    [Fact]
    public void Edits_and_reloads_on_two_threads_do_not_deadlock()
    {
        var (tokens, document) = Set(Json);
        var editor = new System.Threading.Thread(() =>
        {
            for (var i = 0; i < 300; i++)
            {
                document.SetValue("c", i);
            }
        }) { IsBackground = true };
        var reloader = new System.Threading.Thread(() =>
        {
            for (var i = 0; i < 300; i++)
            {
                tokens.Reload(0, Json);
            }
        }) { IsBackground = true };

        editor.Start();
        reloader.Start();

        editor.Join(System.TimeSpan.FromSeconds(30)).ShouldBeTrue("the editing thread did not finish: a lock-order deadlock");
        reloader.Join(System.TimeSpan.FromSeconds(30)).ShouldBeTrue("the reloading thread did not finish: a lock-order deadlock");
    }

    private static (TokenSet Tokens, TokenDocument Document) Set(string json)
    {
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        set.AddLayer(document);
        return (set, document);
    }

    private static List<string> Record(TokenSet tokens)
    {
        var log = new List<string>();
        tokens.Changed += e => log.Add("set " + string.Join(", ", e.Changes.Select(c => $"{c.Path} {c.OldValue?.Number}->{c.NewValue?.Number}")));
        if (tokens.TryGetDouble("a", out _))
        {
            tokens.Single("a").Changed += (old, now) => log.Add($"handle a {old}->{now}");
        }

        return log;
    }
}

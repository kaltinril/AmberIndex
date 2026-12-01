using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.6 <c>ApplyPendingChanges</c> (design, Threading; public API draft 1.9): a change source registers how to open a
/// document's new content and flags it from any thread; the apply re-reads only flagged layers, once, on the calling
/// thread, and is one flag check when nothing is pending. A fake source stands in for the file watcher: no disk, no timers.
/// </summary>
public sealed class PendingChangesTests
{
    private const string Base = """{"$type": "number", "a": {"$value": 1}}""";
    private const string Other = """{"$type": "number", "b": {"$value": 2}}""";

    [Fact]
    public void Apply_re_reads_only_flagged_layers_and_raises_events_on_the_calling_thread()
    {
        var (tokens, first, second) = Two();
        var firstSource = new FakeSource("""{"$type": "number", "a": {"$value": 5}}""");
        var secondSource = new FakeSource(Other);
        var a = tokens.Watch(first, firstSource.Open);
        tokens.Watch(second, secondSource.Open);
        var thread = Environment.CurrentManagedThreadId;
        var events = new List<string>();
        tokens.Changed += e =>
        {
            Environment.CurrentManagedThreadId.ShouldBe(thread);
            events.Add(string.Join(",", e.Changes.Select(c => c.Path)));
        };

        tokens.Flag(a);
        tokens.Flag(a);
        tokens.ApplyPendingChanges();

        (firstSource.Opens, secondSource.Opens).ShouldBe((1, 0));
        events.ShouldBe(["a"]);
        tokens.GetDouble("a").ShouldBe(5);
        first.Version.ShouldBe(1);

        tokens.ApplyPendingChanges();
        firstSource.Opens.ShouldBe(1);
    }

    // The same content again changes nothing: no new version, no event.
    [Fact]
    public void Unchanged_content_is_no_change()
    {
        var (tokens, first, _) = Two();
        var source = new FakeSource(Base);
        var changed = 0;
        tokens.Changed += _ => changed++;

        tokens.Flag(tokens.Watch(first, source.Open));
        tokens.ApplyPendingChanges();

        (source.Opens, changed, first.Version).ShouldBe((1, 0, 0));
    }

    // T07.6.3, QA on PR #46 S2: a source that cannot be read is ReadFailed and is not retried until it is flagged again (the
    // watcher flags it on the next change to the file), so a layer that stays unreadable costs nothing per apply.
    [Fact]
    public void A_failed_read_is_retried_when_flagged_again()
    {
        var (tokens, first, _) = Two();
        var source = new FakeSource("""{"$type": "number", "a": {"$value": 7}}""") { Failures = 1 };
        var watched = tokens.Watch(first, source.Open);

        tokens.Flag(watched);
        tokens.ApplyPendingChanges();

        tokens.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.ReadFailed, (int?)0)]);
        tokens.GetDouble("a").ShouldBe(1);
        tokens.ApplyPendingChanges();
        source.Opens.ShouldBe(1);

        tokens.Flag(watched);
        tokens.ApplyPendingChanges();

        tokens.Errors.ShouldBeEmpty();
        tokens.GetDouble("a").ShouldBe(7);
        source.Opens.ShouldBe(2);
    }

    // A watched file's read failure names the file, never its folders, and the exception's type, never its message, which
    // can hold the full local path.
    [Fact]
    public void A_failed_read_names_the_file_without_its_folders()
    {
        var (tokens, first, _) = Two();
        var source = new FakeSource(Base) { Failures = 1, Failure = "Access to C:/Users/someone/private/game.tokens.json is denied." };
        tokens.Flag(tokens.Watch(first, source.Open, Path.Combine("C:", "Users", "someone", "private", "game.tokens.json")));

        tokens.ApplyPendingChanges();

        tokens.Errors.Single().Message.ShouldBe("The new content of layer 0 could not be read from game.tokens.json (IOException).");
    }

    // S2: a layer that stays unreadable neither rebuilds the set nor allocates once its failure is listed.
    [Fact]
    public void A_persistently_unreadable_layer_does_not_rebuild_the_set()
    {
        var (tokens, first, _) = Two();
        var source = new FakeSource(Base) { Failures = int.MaxValue };
        var watched = tokens.Watch(first, source.Open);
        tokens.Flag(watched);
        tokens.ApplyPendingChanges();
        var generation = tokens.Single("a").State.Generation;
        var errors = 0;
        tokens.ErrorsChanged += _ => errors++;

        for (var i = 0; i < 10; i++)
        {
            tokens.Flag(watched);
            tokens.ApplyPendingChanges();
        }

        tokens.Single("a").State.Generation.ShouldBe(generation);
        errors.ShouldBe(0);
#if NET
        Support.Allocation.Least(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                tokens.ApplyPendingChanges();
            }
        }).ShouldBe(0);
#endif
    }

    // S3: every flagged source is read before any is applied, and any exception an opener throws is a read failure, so one
    // bad source neither escapes nor stops the others; the apply commits once.
    [Fact]
    public void An_opener_that_throws_does_not_stop_the_others()
    {
        var (tokens, first, second) = Two();
        var good = new FakeSource("""{"$type": "number", "b": {"$value": 8}}""");
        tokens.Flag(tokens.Watch(first, () => throw new InvalidOperationException("The opener is broken.")));
        tokens.Flag(tokens.Watch(second, good.Open));
        var generation = tokens.Single("a").State.Generation;

        tokens.ApplyPendingChanges();

        tokens.GetDouble("b").ShouldBe(8);
        tokens.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.ReadFailed, (int?)0)]);
        tokens.Single("a").State.Generation.ShouldBe(generation + 1);
    }

    // Flags are keyed by document, so a moved layer is still found and a removed one is ignored.
    [Fact]
    public void A_flag_follows_its_document()
    {
        var (tokens, first, second) = Two();
        var firstSource = new FakeSource("""{"$type": "number", "a": {"$value": 3}}""");
        var secondSource = new FakeSource(Other);
        var a = tokens.Watch(first, firstSource.Open);
        var b = tokens.Watch(second, secondSource.Open);

        tokens.MoveLayer(0, 1);
        tokens.RemoveLayer(0);
        tokens.Flag(a);
        tokens.Flag(b);
        tokens.ApplyPendingChanges();

        (firstSource.Opens, secondSource.Opens).ShouldBe((1, 0));
        tokens.GetDouble("a").ShouldBe(3);
    }

    // Platform review nit: a document that leaves the set takes its pending source with it.
    [Fact]
    public void A_removed_document_s_source_leaves_the_set()
    {
        var (tokens, first, second) = Two();
        tokens.Watch(first, new FakeSource(Base).Open);
        tokens.Flag(tokens.Watch(second, new FakeSource(Other).Open));

        tokens.RemoveLayer(1);
        tokens.SourceCount.ShouldBe(1);
        tokens.SetLayers([]);

        tokens.SourceCount.ShouldBe(0);
    }

    // Hostile-input check (a check-then-act race): a source flagged after it left the set (a watcher event in flight while
    // the document is removed) leaves nothing pending, so the apply stays idle.
    [Fact]
    public void A_source_flagged_after_it_left_leaves_nothing_pending()
    {
        var (tokens, first, _) = Two();
        var source = tokens.Watch(first, new FakeSource(Base).Open);
        tokens.RemoveLayer(0);

        tokens.Flag(source);

        tokens.PendingCount.ShouldBe(0);
    }

    // Done when: ApplyPendingChanges with nothing pending allocates nothing (Phase 14, T14.2.1).
    [Fact]
    public void An_idle_apply_allocates_nothing()
    {
#if NET
        var (tokens, first, _) = Two();
        tokens.Watch(first, new FakeSource(Base).Open);

        Support.Allocation.Least(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                tokens.ApplyPendingChanges();
            }
        }).ShouldBe(0);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    private static (TokenSet Tokens, TokenDocument First, TokenDocument Second) Two()
    {
        var first = TokenDocument.Load(Base);
        var second = TokenDocument.Load(Other);
        var set = new TokenSet();
        set.AddLayer(first);
        set.AddLayer(second);
        return (set, first, second);
    }

    private sealed class FakeSource(string content)
    {
        public string Content { get; set; } = content;

        public int Failures { get; set; }

        public string Failure { get; set; } = "The file is locked.";

        public int Opens { get; private set; }

        public Stream Open()
        {
            Opens++;
            if (Failures > 0)
            {
                Failures--;
                throw new IOException(Failure);
            }

            return new MemoryStream(Encoding.UTF8.GetBytes(Content));
        }
    }
}

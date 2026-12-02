using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.3 reload from a stream (design: Requirement 5, "Errors never throw during a reload", Threading; public API draft
/// 1.3 "Reload semantics", section 3): one atomic state change, then the set-wide <c>Changed</c>, the per-handle
/// <c>Changed</c> and <c>ErrorsChanged</c>, on the caller's thread. A broken reload never throws; handles keep their last
/// good value and the errors say why.
/// </summary>
public sealed class ReloadTests
{
    private const string Base = """{"$type": "number", "a": {"$value": 1}, "b": {"$value": "{a}"}, "c": {"$value": 3}}""";

    [Fact]
    public void A_reload_raises_the_set_event_once_then_each_changed_handle_on_the_caller_s_thread()
    {
        var (tokens, document) = Set(Base);
        var a = tokens.Single("a");
        var b = tokens.Double("b");
        var c = tokens.Int32("c");
        var log = new List<string>();
        var thread = Environment.CurrentManagedThreadId;
        tokens.Changed += e =>
        {
            Environment.CurrentManagedThreadId.ShouldBe(thread);
            log.Add("set " + string.Join(",", e.Changes.Select(x => x.Path + "=" + x.NewValue!.Value.Number)) + " gen " + e.Generation);
        };
        a.Changed += (old, now) => log.Add($"a {old}->{now}");
        b.Changed += (old, now) => log.Add($"b {old}->{now}");
        c.Changed += (old, now) => log.Add($"c {old}->{now}");
        var generation = a.State.Generation;

        tokens.Reload(0, Stream("""{"$type": "number", "a": {"$value": 2}, "b": {"$value": "{a}"}, "c": {"$value": 3}}"""));

        log.ShouldBe([$"set a=2,b=2 gen {generation + 1}", "a 1->2", "b 1->2"]);
        (a.Value, b.Value, c.Value).ShouldBe((2f, 2d, 3));
        tokens.Layers[0].ShouldBeSameAs(document);
        document.Version.ShouldBe(1);
    }

    // Both numbers read as the double 1 + 2^-24, the midpoint between two floats, but their texts round to different floats
    // (the first just above the midpoint, the second just below), so the float a handle reads changes and the set reports it.
    [Fact]
    public void A_reload_that_changes_only_the_float_a_number_rounds_to_raises_both_events()
    {
        var (tokens, _) = Set("""{"$type": "number", "n": {"$value": 1.00000005960464477550}}""");
        var n = tokens.Single("n");
        var log = new List<string>();
        tokens.Changed += e => log.Add("set " + string.Join(",", e.Changes.Select(x => x.Path)));
        n.Changed += (old, now) => log.Add(FormattableString.Invariant($"n {old:R}->{now:R}"));

        tokens.Reload(0, """{"$type": "number", "n": {"$value": 1.0000000596046447}}""");

        tokens.GetDouble("n").ShouldBe(1.00000005960464477550);
        log.ShouldBe(["set n", FormattableString.Invariant($"n {1.0000001f:R}->{1f:R}")]);
        n.Value.ShouldBe(1f);
    }

    [Fact]
    public void Reload_from_a_string_is_the_same()
    {
        var (tokens, _) = Set(Base);

        tokens.Reload(0, """{"$type": "number", "a": {"$value": 5}}""");

        tokens.GetDouble("a").ShouldBe(5);
    }

    // A broken reload: no throw, handles keep their last good value, the errors say why.
    [Fact]
    public void A_new_circular_alias_keeps_last_good_values_and_reports_the_cycle()
    {
        var (tokens, _) = Set(Base);
        var a = tokens.Single("a");
        var changed = 0;
        var reported = new List<IReadOnlyList<TokenError>>();
        tokens.Changed += _ => changed++;
        tokens.ErrorsChanged += e => reported.Add(e.Errors);

        tokens.Reload(0, Stream("""{"$type": "number", "a": {"$value": "{b}"}, "b": {"$value": "{a}"}, "c": {"$value": 3}}"""));

        changed.ShouldBe(0);
        a.Value.ShouldBe(1f);
        a.State.Error!.Kind.ShouldBe(TokenErrorKind.CircularAlias);
        a.State.Error.ShouldBeSameAs(tokens.Errors.First(e => e.Path == "a"));
        reported.Single().Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.CircularAlias, (string?)"a"), (TokenErrorKind.CircularAlias, "b")]);
        tokens.GetDouble("a").ShouldBe(1);
    }

    // The accessor table: a removed path is KeyNotFound for a query; its handle keeps the last good value, in error.
    [Fact]
    public void A_deleted_token_keeps_its_handle_s_last_good_value()
    {
        var (tokens, _) = Set(Base);
        var c = tokens.Int32("c");
        var changes = new List<TokenChange>();
        tokens.Changed += e => changes.AddRange(e.Changes);

        tokens.Reload(0, Stream("""{"$type": "number", "a": {"$value": 1}, "b": {"$value": "{a}"}}"""));

        c.Value.ShouldBe(3);
        c.State.Error!.Kind.ShouldBe(TokenErrorKind.PathNotFound);
        c.State.Error.Path.ShouldBe("c");
        tokens.Errors.ShouldBe([c.State.Error]);
        changes.Select(x => (x.Path, x.Kind)).ShouldBe([("c", TokenChangeKind.Removed)]);
        Should.Throw<KeyNotFoundException>(() => tokens.GetInt32("c"));
    }

    // Bad JSON: the document keeps the new bytes (round trip), and the set keeps resolving the layer's last good content, so
    // its tokens keep their values, in error (BrokenLayerTests has the layered cases).
    [Fact]
    public void Bad_json_never_throws_and_fixing_it_clears_the_errors()
    {
        var (tokens, document) = Set(Base);
        var a = tokens.Single("a");
        var handleChanges = new List<(float, float)>();
        a.Changed += (old, now) => handleChanges.Add((old, now));
        var reported = new List<IReadOnlyList<TokenError>>();
        tokens.ErrorsChanged += e => reported.Add(e.Errors);

        tokens.Reload(0, Stream("{\"a\": "));

        document.ToString().ShouldBe("{\"a\": ");
        a.Value.ShouldBe(1f);
        tokens.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MalformedJson, (string?)null)]);
        a.State.Error.ShouldBeSameAs(tokens.Errors.Single());
        tokens.GetDouble("a").ShouldBe(1);

        tokens.Reload(0, Stream(Base));

        tokens.Errors.ShouldBeEmpty();
        a.State.IsInError.ShouldBeFalse();
        handleChanges.ShouldBeEmpty();
        reported.Count.ShouldBe(2);
        reported[1].ShouldBeEmpty();

        tokens.Reload(0, Stream("""{"$type": "number", "a": {"$value": 7}}"""));
        handleChanges.ShouldBe([(1f, 7f)]);
    }

    // The draft's handle table: a value the handle cannot convert, or a type change, keeps the last good value and is listed.
    [Fact]
    public void A_value_a_handle_cannot_read_keeps_its_last_good_value_and_is_listed()
    {
        var (tokens, _) = Set(Base);
        var c = tokens.Int32("c");
        var a = tokens.Single("a");

        tokens.Reload(0, Stream("""{"$type": "number", "a": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}}, "b": {"$value": 1}, "c": {"$value": 1.5}}"""));

        (a.Value, c.Value).ShouldBe((1f, 3));
        a.State.Error!.Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        c.State.Error!.Kind.ShouldBe(TokenErrorKind.ConversionFailed);
        tokens.Errors.ShouldBe([c.State.Error, a.State.Error], ignoreOrder: true);
        Should.Throw<FormatException>(() => tokens.GetInt32("c"));
        tokens.GetDouble("c").ShouldBe(1.5);
    }

    // S5: a raw handle reads any type, so a type change is a new value for it, not an error.
    [Fact]
    public void A_raw_handle_follows_a_type_change()
    {
        var (tokens, _) = Set("""{"a": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}}}""");
        var raw = tokens.Raw("a");
        var changes = new List<string>();
        raw.Changed += (old, now) => changes.Add(old.Type + " -> " + now.Type + " " + now.GetRawText());

        tokens.Reload(0, """{"a": {"$type": "number", "$value": 1}}""");

        changes.ShouldBe(["color -> number 1"]);
        raw.State.IsInError.ShouldBeFalse();
    }

    // The draft, section 3: a stream that throws IOException is ReadFailed, never thrown; the document keeps its content.
    [Fact]
    public void A_stream_that_fails_is_ReadFailed_and_the_document_is_kept()
    {
        var (tokens, document) = Set(Base);

        tokens.Reload(0, new FailingStream());

        tokens.Errors.Select(e => (e.Kind, e.LayerIndex, e.Document)).ShouldBe([(TokenErrorKind.ReadFailed, (int?)0, (TokenDocument?)document)]);
        document.Version.ShouldBe(0);
        tokens.GetDouble("a").ShouldBe(1);

        tokens.Reload(0, Stream(Base));
        tokens.Errors.ShouldBeEmpty();
    }

    // An exception's message can hold a full local path (a user name, a folder layout), and errors are shown and logged, so
    // the report names the exception's type only.
    [Fact]
    public void A_failed_read_reports_the_exception_type_not_its_message()
    {
        var (tokens, _) = Set(Base);

        tokens.Reload(0, new FailingStream(failure: new IOException("Could not read C:/Users/someone/private/game.tokens.json.")));

        tokens.Errors.Single().Message.ShouldBe("The new content of layer 0 could not be read (IOException).");
    }

    // S4: whatever a caller's stream throws while it is read (other than a fatal runtime error) is ReadFailed.
    [Theory]
    [InlineData("access")]
    [InlineData("data")]
    [InlineData("disposed")]
    public void Any_failure_reading_the_stream_is_ReadFailed(string failure)
    {
        var (tokens, document) = Set(Base);
        Exception thrown = failure switch
        {
            "access" => new UnauthorizedAccessException("Denied."),
            "data" => new InvalidDataException("Bad data."),
            _ => new ObjectDisposedException("stream"),
        };

        tokens.Reload(0, new FailingStream(failure: thrown));

        tokens.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.ReadFailed]);
        document.Version.ShouldBe(0);
    }

    [Fact]
    public void Programmer_errors_throw()
    {
        var (tokens, _) = Set(Base);

        Should.Throw<ArgumentOutOfRangeException>(() => tokens.Reload(1, Stream(Base)));
        Should.Throw<ArgumentOutOfRangeException>(() => tokens.Reload(-1, Base));
        Should.Throw<ArgumentNullException>(() => tokens.Reload(0, (Stream)null!));
        Should.Throw<ArgumentNullException>(() => tokens.Reload(0, (string)null!));
        Should.Throw<ArgumentException>(() => tokens.Reload(0, new FailingStream(canRead: false)));
    }

    // T07.3.3: a handler that reloads or reads sees the new state and does not deadlock.
    [Fact]
    public void A_handler_may_read_and_reload()
    {
        var (tokens, _) = Set(Base);
        var seen = new List<double>();
        tokens.Changed += _ =>
        {
            seen.Add(tokens.GetDouble("a"));
            if (seen.Count == 1)
            {
                tokens.Reload(0, """{"$type": "number", "a": {"$value": 3}}""");
            }
        };

        tokens.Reload(0, """{"$type": "number", "a": {"$value": 2}}""");

        seen.ShouldBe([2, 3]);
        tokens.GetDouble("a").ShouldBe(3);
    }

    // QA on PR #46, S1: a change made by a handler delivers its events after the outer change's, never in the middle of them.
    [Fact]
    public void A_handler_s_change_delivers_its_events_after_the_outer_change_s()
    {
        var (tokens, _) = Set("""{"$type": "number", "a": {"$value": 1}}""");
        var h = tokens.Single("a");
        var log = new List<string>();
        tokens.Changed += e =>
        {
            log.Add("set g" + e.Generation);
            if (log.Count == 1)
            {
                tokens.Reload(0, """{"$type": "number", "a": {"$value": 3}}""");
            }
        };
        h.Changed += (old, now) => log.Add($"h {old}->{now}");
        tokens.ErrorsChanged += e => log.Add("errors g" + e.Generation);
        var g = h.State.Generation;

        tokens.Reload(0, """{"$type": "number", "a": {"$value": 2}, "bad": {"$value": "x"}}""");

        log.ShouldBe([$"set g{g + 1}", "h 1->2", $"errors g{g + 1}", $"set g{g + 2}", "h 2->3", $"errors g{g + 2}"]);
    }

    // T07.3.4: a change to warnings alone raises the errors event, with the whole list, and no Changed; no change raises nothing.
    [Fact]
    public void A_warning_only_change_raises_the_errors_event_alone()
    {
        var (tokens, _) = Set(Base);
        var changed = 0;
        var reported = new List<IReadOnlyList<TokenError>>();
        tokens.Changed += _ => changed++;
        tokens.ErrorsChanged += e => reported.Add(e.Errors);

        tokens.Reload(0, """{"$type": "number", "a": {"$value": 1}, "b": {"$value": "{a}"}, "c": {"$value": 3, "$value": 3}}""");

        changed.ShouldBe(0);
        reported.Single().Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.DuplicateKey, TokenErrorSeverity.Warning, (string?)"c")]);

        tokens.Reload(0, """{"$type": "number", "a": {"$value": 1}, "b": {"$value": "{a}"}, "c": {"$value": 3, "$value": 3}}""");

        (changed, reported.Count).ShouldBe((0, 1));
    }

    // The stream is read outside the writer lock, so another thread may move the layer meanwhile: the content belongs to
    // the document the index named when the reload began, wherever it sits now, never to the document that took its index.
    [Fact]
    public void A_layer_moved_while_its_stream_is_read_receives_the_content_at_its_new_place()
    {
        var a = TokenDocument.Load("""{"$type": "number", "a": {"$value": 1}}""");
        var b = TokenDocument.Load("""{"$type": "number", "b": {"$value": 2}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(a);
        tokens.AddLayer(b);
        var changes = new List<TokenChange>();
        tokens.Changed += e => changes.AddRange(e.Changes);

        tokens.Reload(0, new ActingStream("""{"$type": "number", "a": {"$value": 10}}""", () => tokens.MoveLayer(0, 1)));

        tokens.Layers.ShouldBe([b, a]);
        a.ToString().ShouldBe("""{"$type": "number", "a": {"$value": 10}}""");
        b.ToString().ShouldBe("""{"$type": "number", "b": {"$value": 2}}""");
        (tokens.GetDouble("a"), tokens.GetDouble("b")).ShouldBe((10d, 2d));
        tokens.Errors.ShouldBeEmpty();
        changes.Select(x => (x.Path, x.Kind)).ShouldBe([("a", TokenChangeKind.Updated)]);
    }

    // A layer removed meanwhile has no place in the set to receive the content: the set and the document are unchanged,
    // as ApplyPendingChanges leaves a flagged document that left the set.
    [Fact]
    public void A_layer_removed_while_its_stream_is_read_is_not_reloaded()
    {
        var a = TokenDocument.Load("""{"$type": "number", "a": {"$value": 1}}""");
        var b = TokenDocument.Load("""{"$type": "number", "b": {"$value": 2}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(a);
        tokens.AddLayer(b);
        var changed = 0;
        tokens.Changed += _ => changed++;

        tokens.Reload(0, new ActingStream("""{"$type": "number", "a": {"$value": 10}}""", () => tokens.RemoveLayer(0)));

        tokens.Layers.ShouldBe([b]);
        a.ToString().ShouldBe("""{"$type": "number", "a": {"$value": 1}}""");
        a.Version.ShouldBe(0);
        b.ToString().ShouldBe("""{"$type": "number", "b": {"$value": 2}}""");
        tokens.GetDouble("b").ShouldBe(2);
        tokens.Errors.ShouldBeEmpty();
        changed.ShouldBe(1);
    }

    private static (TokenSet Tokens, TokenDocument Document) Set(string json)
    {
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        set.AddLayer(document);
        return (set, document);
    }

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));

    // The content, read like a file, with an action that runs once, on the first read: what another thread does meanwhile.
    private sealed class ActingStream(string json, Action onFirstRead) : Stream
    {
        private readonly MemoryStream content = Stream(json);
        private Action? pending = onFirstRead;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (pending is { } action)
            {
                pending = null;
                action();
            }

            return content.Read(buffer, offset, count);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class FailingStream(bool canRead = true, Exception? failure = null) : Stream
    {
        public override bool CanRead => canRead;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw failure ?? new IOException("The file is locked.");

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

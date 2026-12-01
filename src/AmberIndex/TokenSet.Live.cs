using System;
using System.Collections.Generic;
using System.IO;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <content>
/// Live sets: reloads, change events and errors events. Every change to the set builds a whole new state off to
/// the side and publishes it with one write under the writer lock; its events fire after the lock is released, on the
/// thread that made the change (design, Threading; object model section 6).
/// </content>
public sealed partial class TokenSet
{
    /// <summary>
    /// Occurs when a change to the set alters resolved values, with every changed path and its old and new value; not at
    /// all when no resolved value changed. Raised on the thread that changed the set, after the new state is published and
    /// before the handles' own <see cref="TokenHandle{T}.Changed"/> events.
    /// </summary>
    public event Action<TokenSetChangedEventArgs>? Changed;

    /// <summary>
    /// Occurs when a change to the set changes <see cref="Errors"/>, warnings included, with the whole current list; not at
    /// all when the list is the same. Raised after <see cref="Changed"/> and the handles' events.
    /// </summary>
    public event Action<TokenErrorsChangedEventArgs>? ErrorsChanged;

    /// <summary>
    /// Replaces one layer's content from a stream and resolves the set again. Never throws for content: problems are
    /// reported in <see cref="Errors"/> and <see cref="ErrorsChanged"/>, and handles keep their last good values.
    /// </summary>
    /// <param name="layerIndex">The layer's index in <see cref="Layers"/>.</param>
    /// <param name="utf8Json">The new content, read to its end; the caller keeps ownership.</param>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="utf8Json"/> cannot be read.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layerIndex"/> is not a layer's index.</exception>
    /// <remarks>
    /// <para>
    /// <see cref="Layers"/> keeps the same <see cref="TokenDocument"/>: its content becomes its next version
    /// (<see cref="TokenDocument.Version"/> grows by one) and its load options are kept. A stream that throws an
    /// exception while it is read (an <see cref="IOException"/>, an <see cref="UnauthorizedAccessException"/>, bad data, a
    /// disposed stream) is reported as <see cref="TokenErrorKind.ReadFailed"/> and the document keeps its content. Content that is not valid JSON becomes the document's content all the same (its bytes are kept
    /// for saving), so its tokens leave the set until a reload fixes it.
    /// </para>
    /// <para>
    /// The content goes to the document that is the layer when the call begins, wherever another thread's
    /// <see cref="MoveLayer(int, int)"/> puts it while the stream is read. A document that <see cref="RemoveLayer(int)"/>
    /// or <see cref="SetLayers(IEnumerable{TokenDocument})"/> takes out of the set meanwhile is not reloaded: the
    /// content is dropped and the set and the document are unchanged, as <see cref="ApplyPendingChanges"/> leaves a
    /// flagged document that left the set.
    /// </para>
    /// </remarks>
    public void Reload(int layerIndex, Stream utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        if (!utf8Json.CanRead)
        {
            throw new ArgumentException("The stream does not support reading.", nameof(utf8Json));
        }

        var document = LayerAt(layerIndex);
        byte[] source;
        try
        {
            source = Internal.Utf8Source.ReadAll(utf8Json);
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            Apply(document, null, exception);
            return;
        }

        Apply(document, TokenDocument.Load(source, document.Options), null);
    }

    /// <summary>Replaces one layer's content from a string and resolves the set again; as <see cref="Reload(int, Stream)"/>.</summary>
    /// <param name="layerIndex">The layer's index in <see cref="Layers"/>.</param>
    /// <param name="json">The new content.</param>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layerIndex"/> is not a layer's index.</exception>
    public void Reload(int layerIndex, string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var document = LayerAt(layerIndex);
        Apply(document, TokenDocument.Load(json, document.Options), null);
    }

    /// <summary>Removes one layer and resolves the set again, raising events for what changed; the document is free to join another set.</summary>
    /// <param name="layerIndex">The layer's index in <see cref="Layers"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layerIndex"/> is not a layer's index.</exception>
    public void RemoveLayer(int layerIndex)
    {
        PendingEvents events;
        lock (layerLock)
        {
            var current = snapshot;
            var document = LayerAt(layerIndex);
            var documents = new List<TokenDocument>(current.Documents);
            var failures = new List<TokenError?>(current.ReadFailures);
            documents.RemoveAt(layerIndex);
            failures.RemoveAt(layerIndex);
            events = Commit(documents.ToArray(), failures.ToArray());
            document.Leave(this);
            Unwatch(document);
        }

        events.Raise();
    }

    /// <summary>
    /// Replaces the whole stack in one change, resolving the set once and raising one set of events for what changed; a
    /// document already in the stack may stay, and one left out is free to join another set.
    /// </summary>
    /// <param name="documents">The new stack, in order: a later one overrides an earlier one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="documents"/> or one of its documents is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A document appears more than once.</exception>
    /// <exception cref="InvalidOperationException">A document is a layer of another set.</exception>
    /// <remarks>On an exception the set is unchanged.</remarks>
    public void SetLayers(IEnumerable<TokenDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var stack = new List<TokenDocument>(documents);
        for (var i = 0; i < stack.Count; i++)
        {
            if (stack[i] is null)
            {
                throw new ArgumentNullException(nameof(documents), "A document in the stack is null.");
            }

            if (stack.IndexOf(stack[i]) != i)
            {
                throw new ArgumentException("A document appears more than once in the stack.", nameof(documents));
            }
        }

        PendingEvents events;
        lock (layerLock)
        {
            var current = snapshot;
            foreach (var document in stack)
            {
                if (document.Owner is { } owner && !ReferenceEquals(owner, this))
                {
                    throw new InvalidOperationException("A document is a layer of another token set; a document belongs to at most one set at a time.");
                }
            }

            var joined = new List<TokenDocument>();
            foreach (var document in stack)
            {
                if (document.Owner is null)
                {
                    if (document.Join(this) is not null)
                    {
                        // Another set took it between the check and the claim: undo this call's claims and change nothing.
                        joined.ForEach(d => d.Leave(this));
                        throw new InvalidOperationException("A document is a layer of another token set; a document belongs to at most one set at a time.");
                    }

                    joined.Add(document);
                }
            }

            var failures = new TokenError?[stack.Count];
            for (var i = 0; i < stack.Count; i++)
            {
                var kept = Array.IndexOf(current.Documents, stack[i]);
                failures[i] = kept >= 0 ? current.ReadFailures[kept] : null;
            }

            events = Commit(stack.ToArray(), failures);
            foreach (var document in current.Documents)
            {
                if (!stack.Contains(document))
                {
                    document.Leave(this);
                    Unwatch(document);
                }
            }
        }

        events.Raise();
    }

    /// <summary>Moves one layer to another place in the stack and resolves the set again, raising events for what changed.</summary>
    /// <param name="fromIndex">The layer's index in <see cref="Layers"/>.</param>
    /// <param name="toIndex">Its index after the move.</param>
    /// <exception cref="ArgumentOutOfRangeException">Either index is not a layer's index.</exception>
    public void MoveLayer(int fromIndex, int toIndex)
    {
        PendingEvents events;
        lock (layerLock)
        {
            var current = snapshot;
            LayerAt(fromIndex);
            if (toIndex < 0 || toIndex >= current.Documents.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(toIndex), toIndex, "There is no layer at this index.");
            }

            var documents = new List<TokenDocument>(current.Documents);
            var failures = new List<TokenError?>(current.ReadFailures);
            var document = documents[fromIndex];
            var failure = failures[fromIndex];
            documents.RemoveAt(fromIndex);
            failures.RemoveAt(fromIndex);
            documents.Insert(toIndex, document);
            failures.Insert(toIndex, failure);
            events = Commit(documents.ToArray(), failures.ToArray());
        }

        events.Raise();
    }

    // An applied edit to one of the set's documents; the set resolves again and raises what a reload with the edited
    // bytes would. Called with no document lock held.
    // Whether a simple number edit may patch the state instead of resolving in full; tests switch it off for the oracle.
    internal bool PatchEdits { get; set; } = true;

    // How many edits were applied by patching, for tests.
    internal int PatchedEdits { get; private set; }

    internal void DocumentEdited(TokenDocument document, string? numberPath)
    {
        PendingEvents events;
        lock (layerLock)
        {
            var current = snapshot;
            var layer = Array.IndexOf(current.Documents, document);
            if (layer < 0)
            {
                return;
            }

            // A number set over a number on a token nothing depends on patches the state; anything else resolves.
            if (numberPath is not null && PatchEdits && current.TryPatch(layer, document, numberPath) is { } patched)
            {
                var (table, errors) = Refresh(patched, current.Handles);
                var next = patched.WithHandles(table, errors);
                snapshot = next;
                PatchedEdits++;
                events = new PendingEvents(this, current, next, singles.Snapshot(), doubles.Snapshot(), int32s.Snapshot(), raws.Snapshot(), TypedSnapshot());
            }
            else
            {
                events = Commit(current.Documents, current.ReadFailures);
            }
        }

        events.Raise();
    }

    private TokenDocument LayerAt(int layerIndex)
    {
        var documents = snapshot.Documents;
        return layerIndex >= 0 && layerIndex < documents.Length
            ? documents[layerIndex]
            : throw new ArgumentOutOfRangeException(nameof(layerIndex), layerIndex, "There is no layer at this index.");
    }

    // A reload's content, or its read failure, applied to the document the call began with: the stream was read outside
    // the lock, so the layer's index is taken again here, where it sits now; a document that left the set meanwhile has
    // no layer to receive either, and the set stays as it is.
    private void Apply(TokenDocument document, TokenDocument? loaded, Exception? failure)
    {
        PendingEvents events;
        lock (layerLock)
        {
            var current = snapshot;
            var layerIndex = Array.IndexOf(current.Documents, document);
            if (layerIndex < 0)
            {
                return;
            }

            if (loaded is not null)
            {
                document.ReplaceWith(loaded);
            }

            var failures = (TokenError?[])current.ReadFailures.Clone();
            failures[layerIndex] = failure is null ? null : ReadFailure(layerIndex, failure);
            events = Commit(current.Documents, failures);
        }

        events.Raise();
    }

    // Builds and publishes the next state; called under the writer lock. The events are raised by the caller once the lock
    // is released, so a handler may read or change the set.
    private PendingEvents Commit(TokenDocument[] documents, TokenError?[] readFailures)
    {
        var old = snapshot;
        var built = Snapshot.Build(documents, old, readFailures);
        var (table, errors) = Refresh(built, old.Handles);
        var next = built.WithHandles(table, errors);
        snapshot = next;
        return new PendingEvents(this, old, next, singles.Snapshot(), doubles.Snapshot(), int32s.Snapshot(), raws.Snapshot(), TypedSnapshot());
    }

    // The sets whose events this thread is delivering, each with the changes its handlers made meanwhile (PendingEvents.Raise).
    [ThreadStatic]
    private static List<(TokenSet Set, Queue<PendingEvents> Queue)>? Draining;

    /// <summary>The events one change raises, computed from its old and new state after the writer lock is released.</summary>
    private readonly struct PendingEvents
    {
        private readonly TokenSet set;
        private readonly Snapshot old;
        private readonly Snapshot next;
        private readonly SingleTokenHandle[] singles;
        private readonly DoubleTokenHandle[] doubles;
        private readonly Int32TokenHandle[] int32s;
        private readonly RawTokenHandle[] raws;
        private readonly Array?[] typed;

        public PendingEvents(
            TokenSet set, Snapshot old, Snapshot next, SingleTokenHandle[] singles, DoubleTokenHandle[] doubles, Int32TokenHandle[] int32s, RawTokenHandle[] raws,
            Array?[] typed)
        {
            this.typed = typed;
            this.set = set;
            this.old = old;
            this.next = next;
            this.singles = singles;
            this.doubles = doubles;
            this.int32s = int32s;
            this.raws = raws;
        }

        // Delivers this change's events, or, when a handler of this set is already running on this thread (it made this
        // change), queues them behind that change's, so a re-entrant change's events come after the outer change's, in
        // order. Changes on other threads raise on their own thread, as the threading contract says.
        public void Raise()
        {
            var draining = Draining ??= [];
            foreach (var (owner, queue) in draining)
            {
                if (ReferenceEquals(owner, set))
                {
                    queue.Enqueue(this);
                    return;
                }
            }

            var pending = new Queue<PendingEvents>();
            draining.Add((set, pending));
            try
            {
                Deliver();
                while (pending.Count > 0)
                {
                    pending.Dequeue().Deliver();
                }
            }
            finally
            {
                for (var i = draining.Count - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(draining[i].Set, set))
                    {
                        draining.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        // The set-wide event first, then each handle whose value changed, then the errors event (public API draft 1.3, 4).
        private void Deliver()
        {
            var same = new SnapshotDiff.SameValues();
            if (set.Changed is { } changed)
            {
                // A patch changed one token, so only it is compared; a rebuild is diffed in full.
                var changes = next.PatchedFrom(old) is var (before, after)
                    ? SnapshotDiff.Single(before, after)
                    : SnapshotDiff.Compute(old.Root, next.Root, same);
                if (changes.Count > 0)
                {
                    changed(new TokenSetChangedEventArgs(changes.AsReadOnly(), next.Generation));
                }
            }

            Raise(singles, old.Handles.Singles, next.Handles.Singles, static (a, b) => a == b);
            Raise(doubles, old.Handles.Doubles, next.Handles.Doubles, static (a, b) => a == b);
            Raise(int32s, old.Handles.Int32s, next.Handles.Int32s, static (a, b) => a == b);
            RaiseRaws(same);
            set.RaiseTyped(typed, old.Handles, next.Handles);

            if (!SameErrors(old.Errors, next.Errors))
            {
                set.ErrorsChanged?.Invoke(new TokenErrorsChangedEventArgs(next.Errors, next.Generation));
            }
        }

        // Raw handles compare by the set diff's rule (the resolved value, typed values by Equals), so the set event and a raw
        // handle agree; a handle with no value on one side (a missing path, a broken token) compares the raw values it holds.
        private void RaiseRaws(SnapshotDiff.SameValues same)
        {
            var before = old.Handles.Raws;
            var after = next.Handles.Raws;
            for (var i = 0; i < before.Length && i < raws.Length; i++)
            {
                var path = raws[i].Path;
                var changed = old.Find(path)?.Token?.Good() is { } was && next.Find(path)?.Token?.Good() is { } now
                    ? !same.Same(was, now)
                    : !same.Same(new TokenValue(TokenValueKind.Raw, 0, 0, before[i].Value), new TokenValue(TokenValueKind.Raw, 0, 0, after[i].Value));
                if (changed)
                {
                    raws[i].OnChanged(before[i].Value, after[i].Value);
                }
            }
        }

        private static void Raise<T, THandle>(THandle[] handles, TokenHandleState<T>[] before, TokenHandleState<T>[] after, Func<T, T, bool> same)
            where THandle : TokenHandle<T>
        {
            for (var i = 0; i < before.Length && i < handles.Length; i++)
            {
                if (!same(before[i].Value, after[i].Value))
                {
                    handles[i].OnChanged(before[i].Value, after[i].Value);
                }
            }
        }

        private static bool SameErrors(IReadOnlyList<TokenError> a, IReadOnlyList<TokenError> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }

            for (var i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }
}

/// <summary>The changes one change to a <see cref="TokenSet"/> made to resolved values.</summary>
public sealed class TokenSetChangedEventArgs
{
    internal TokenSetChangedEventArgs(IReadOnlyList<TokenChange> changes, int generation)
    {
        Changes = changes;
        Generation = generation;
    }

    /// <summary>Gets every changed path with its old and new value, in document order, then the removed paths.</summary>
    public IReadOnlyList<TokenChange> Changes { get; }

    /// <summary>Gets the generation of the set's new state, which grows with every change, for ordering events.</summary>
    public int Generation { get; }

    // Built on first use by a live mapping and shared by every other one that reads this change. Two threads reading one
    // change may each build an equal tree; either is kept.
    internal Mapping.ChangedPathTree ChangedPaths => changedPaths ??= new Mapping.ChangedPathTree(Changes);

    private Mapping.ChangedPathTree? changedPaths;
}

/// <summary>The whole current error list after a change to a <see cref="TokenSet"/> changed it.</summary>
public sealed class TokenErrorsChangedEventArgs
{
    internal TokenErrorsChangedEventArgs(IReadOnlyList<TokenError> errors, int generation)
    {
        Errors = errors;
        Generation = generation;
    }

    /// <summary>Gets the current <see cref="TokenSet.Errors"/>.</summary>
    public IReadOnlyList<TokenError> Errors { get; }

    /// <summary>Gets the generation of the set's new state, which grows with every change, for ordering events.</summary>
    public int Generation { get; }
}

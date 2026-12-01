using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace AmberIndex;

/// <content>
/// Pending changes (design, Threading; public API draft 1.9, "No I/O in the core"): a source, such as a
/// <see cref="TokenFileWatcher"/>, registers how to open a document's new content and flags the document from any thread;
/// <see cref="ApplyPendingChanges"/> re-reads the flagged documents on the caller's thread. The set itself never opens a
/// file.
/// </content>
public sealed partial class TokenSet
{
    private readonly object sourcesLock = new();
    private PendingSource[] sources = [];
    private int pending;

    /// <summary>
    /// Re-reads every layer a change source (a <see cref="TokenFileWatcher"/>) has flagged since the last call, resolves the
    /// set once, and raises the change and errors events on this thread. When nothing is flagged it is one flag check and
    /// allocates nothing, so a game loop may call it every frame. Never throws for content or for a source that fails.
    /// </summary>
    /// <remarks>
    /// Every flagged layer is read before any is applied. A layer whose content cannot be read (the file is locked, or
    /// missing between an editor's write and rename; any exception its source throws) is reported as
    /// <see cref="TokenErrorKind.ReadFailed"/> and read again when it is next flagged; a watcher flags it on the next change
    /// to its file. Content that is not valid JSON (a file still being written) becomes the document's content while the set
    /// keeps the layer's last good tokens. A call that changes no document and no read failure changes nothing at all.
    /// </remarks>
    public void ApplyPendingChanges()
    {
        if (Volatile.Read(ref pending) == 0)
        {
            return;
        }

        PendingEvents events;
        lock (layerLock)
        {
            var current = snapshot;
            var failures = (TokenError?[])current.ReadFailures.Clone();
            var reads = new List<(TokenDocument Document, byte[] Content)>();
            foreach (var source in Volatile.Read(ref sources))
            {
                if (Interlocked.Exchange(ref source.Flagged, 0) == 0)
                {
                    continue;
                }

                Interlocked.Decrement(ref pending);
                var index = Array.IndexOf(current.Documents, source.Document);
                if (index < 0)
                {
                    continue;
                }

                try
                {
                    using var stream = source.Open();
                    reads.Add((source.Document, Internal.Utf8Source.ReadAll(stream)));
                    failures[index] = null;
                }
                catch (Exception exception) when (IsReadFailure(exception))
                {
                    failures[index] = ReadFailure(index, exception, source.File);
                }
            }

            // Every read is done; apply them together, so one failing source leaves the others' content consistent.
            var replaced = false;
            foreach (var (document, content) in reads)
            {
                if (!document.Source.Span.SequenceEqual(content))
                {
                    document.ReplaceWith(TokenDocument.Load(content, document.Options));
                    replaced = true;
                }
            }

            if (!replaced && SameFailures(current.ReadFailures, failures))
            {
                return;
            }

            events = Commit(current.Documents, failures);
        }

        events.Raise();
    }

    // Any exception reading a layer's new content is a read failure, reported, never thrown, except the runtime's own fatal
    // ones (object model section 5; QA on PR #46, S3 and S4).
    internal static bool IsReadFailure(Exception exception) =>
        exception is not (OutOfMemoryException or ThreadAbortException or StackOverflowException);

    // The exception's type and the file's name only: an exception's message can hold the full local path (a user name, the
    // folder layout), and errors are shown and logged.
    internal static TokenError ReadFailure(int layer, Exception exception, string? file = null) =>
        new(
            TokenErrorKind.ReadFailed,
            TokenErrorSeverity.Error,
            null,
            $"The new content of layer {layer} could not be read{(file is null ? string.Empty : " from " + Path.GetFileName(file))} ({exception.GetType().Name}).",
            line: 0,
            column: 0);

    private static bool SameFailures(TokenError?[] before, TokenError?[] after)
    {
        for (var i = 0; i < before.Length; i++)
        {
            if (!Equals(before[i], after[i]))
            {
                return false;
            }
        }

        return true;
    }

    // How many documents have a registered source, for tests.
    internal int SourceCount => Volatile.Read(ref sources).Length;

    // How many flags are waiting for the next apply, for tests.
    internal int PendingCount => Volatile.Read(ref pending);

    // Registers how to open a document's new content, or replaces the opener of one already registered; file is the path
    // the opener reads, if any, for naming it in a read failure.
    internal PendingSource Watch(TokenDocument document, Func<Stream> open, string? file = null)
    {
        lock (sourcesLock)
        {
            foreach (var source in sources)
            {
                if (ReferenceEquals(source.Document, document))
                {
                    source.Open = open;
                    source.File = file;
                    return source;
                }
            }

            var added = new PendingSource(document, open) { File = file };
            var grown = new PendingSource[sources.Length + 1];
            Array.Copy(sources, grown, sources.Length);
            grown[sources.Length] = added;
            Volatile.Write(ref sources, grown);
            return added;
        }
    }

    // Removes a document's source: it left the set, or its watcher was disposed. A flag it held is dropped.
    internal void Unwatch(TokenDocument document)
    {
        lock (sourcesLock)
        {
            var index = Array.FindIndex(sources, source => ReferenceEquals(source.Document, document));
            if (index < 0)
            {
                return;
            }

            // Marked first, then the flag taken: a Flag racing this either sees the mark and takes its own flag back, or its
            // flag is taken here; either way it is counted off exactly once.
            Volatile.Write(ref sources[index].Detached, true);
            if (Interlocked.Exchange(ref sources[index].Flagged, 0) == 1)
            {
                Interlocked.Decrement(ref pending);
            }

            var shrunk = new PendingSource[sources.Length - 1];
            Array.Copy(sources, shrunk, index);
            Array.Copy(sources, index + 1, shrunk, index, shrunk.Length - index);
            Volatile.Write(ref sources, shrunk);
        }
    }

    // Flags a document for the next ApplyPendingChanges; from any thread, taking no lock.
    internal void Flag(PendingSource source)
    {
        if (Interlocked.Exchange(ref source.Flagged, 1) == 0)
        {
            Interlocked.Increment(ref pending);
            if (Volatile.Read(ref source.Detached) && Interlocked.Exchange(ref source.Flagged, 0) == 1)
            {
                // The source left the set (Unwatch) while it was being flagged: nothing will ever apply it.
                Interlocked.Decrement(ref pending);
            }
        }
    }
}

/// <summary>How to open one document's new content, and whether it is flagged; keyed by document, which survives moves.</summary>
internal sealed class PendingSource
{
    public PendingSource(TokenDocument document, Func<Stream> open)
    {
        Document = document;
        Open = open;
    }

    public TokenDocument Document { get; }

    public Func<Stream> Open { get; set; }

    public string? File { get; set; }

    // 1 while flagged; changed with Interlocked only.
    public int Flagged;

    // Set once the source has left the set, so a late flag is not counted (TokenSet.Unwatch, TokenSet.Flag).
    public bool Detached;
}

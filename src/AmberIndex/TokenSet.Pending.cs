using System;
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
    /// allocates nothing, so a game loop may call it every frame. Never throws for content.
    /// </summary>
    /// <remarks>
    /// A layer whose content cannot be read (the file is locked, or missing between an editor's write and rename) is
    /// reported as <see cref="TokenErrorKind.ReadFailed"/> and stays flagged, as does one whose content is not yet valid
    /// JSON (a file still being written); the next call retries.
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
            var read = false;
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

                read = true;
                byte[] content;
                try
                {
                    using var stream = source.Open();
                    content = Internal.Utf8Source.ReadAll(stream);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failures[index] = new TokenError(TokenErrorKind.ReadFailed, TokenErrorSeverity.Error, null, $"The new content of layer {index} could not be read: {exception.Message}", line: 0, column: 0);
                    Flag(source);
                    continue;
                }

                failures[index] = null;
                var document = source.Document;
                if (!document.Source.Span.SequenceEqual(content))
                {
                    var loaded = TokenDocument.Load(content, document.Options);
                    document.ReplaceWith(loaded);
                    if (loaded.Root is null)
                    {
                        // Most likely a file still being written: read it again next time.
                        Flag(source);
                    }
                }
            }

            if (!read)
            {
                return;
            }

            events = Commit(current.Documents, failures);
        }

        events.Raise();
    }

    // Registers how to open a document's new content, or replaces the opener of one already registered.
    internal PendingSource Watch(TokenDocument document, Func<Stream> open)
    {
        lock (sourcesLock)
        {
            foreach (var source in sources)
            {
                if (ReferenceEquals(source.Document, document))
                {
                    source.Open = open;
                    return source;
                }
            }

            var added = new PendingSource(document, open);
            var grown = new PendingSource[sources.Length + 1];
            Array.Copy(sources, grown, sources.Length);
            grown[sources.Length] = added;
            Volatile.Write(ref sources, grown);
            return added;
        }
    }

    // Flags a document for the next ApplyPendingChanges; from any thread, taking no lock.
    internal void Flag(PendingSource source)
    {
        if (Interlocked.Exchange(ref source.Flagged, 1) == 0)
        {
            Interlocked.Increment(ref pending);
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

    // 1 while flagged; changed with Interlocked only.
    public int Flagged;
}

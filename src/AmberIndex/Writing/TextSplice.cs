using System;
using System.Collections.Generic;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>The writer's one text operation: replace spans of a document's source, leaving every other byte as it was.</summary>
internal static class TextSplice
{
    /// <summary>
    /// Returns a new buffer holding <paramref name="source"/> with <paramref name="span"/> replaced by
    /// <paramref name="replacement"/>. The source is never modified: document versions are copy-on-write (object model
    /// section 2), so a <see cref="RawTokenValue"/> over the old buffer stays valid.
    /// </summary>
    public static byte[] Replace(byte[] source, TextSpan span, ReadOnlySpan<byte> replacement)
    {
        var result = new byte[source.Length - span.Length + replacement.Length];
        source.AsSpan(0, span.Start).CopyTo(result);
        replacement.CopyTo(result.AsSpan(span.Start));
        source.AsSpan(span.End).CopyTo(result.AsSpan(span.Start + replacement.Length));
        return result;
    }

    /// <summary>
    /// Returns a new buffer holding <paramref name="source"/> with every splice applied in one copy. The splices are in
    /// source order and do not overlap; every span refers to <paramref name="source"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The splices are out of order or overlap.</exception>
    public static byte[] Replace(byte[] source, IReadOnlyList<Splice> splices)
    {
        var length = source.Length;
        foreach (var splice in splices)
        {
            length += splice.Text.Length - splice.Span.Length;
        }

        var result = new byte[length];
        var from = 0;
        var to = 0;
        foreach (var splice in splices)
        {
            if (splice.Span.Start < from)
            {
                throw new ArgumentException("Splices must be in source order and must not overlap.", nameof(splices));
            }

            source.AsSpan(from, splice.Span.Start - from).CopyTo(result.AsSpan(to));
            to += splice.Span.Start - from;
            splice.Text.CopyTo(result, to);
            to += splice.Text.Length;
            from = splice.Span.End;
        }

        source.AsSpan(from).CopyTo(result.AsSpan(to));
        return result;
    }
}

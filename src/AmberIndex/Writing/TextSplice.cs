using System;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>The writer's one text operation: replace one span of a document's source, leaving every other byte as it was.</summary>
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
}

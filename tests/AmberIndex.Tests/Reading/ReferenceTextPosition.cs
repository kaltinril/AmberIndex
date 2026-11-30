using System;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// Frozen copy of the per-offset position conversion that <c>TextPositionCursor</c> replaced: the oracle for
/// its equivalence tests. Never optimize or "fix" this copy.
/// </summary>
internal static class ReferenceTextPosition
{
    public static (int Line, int Column) FromOffset(ReadOnlySpan<byte> source, int contentStart, int offset)
    {
        var line = 1;
        var lineStart = contentStart;
        for (var i = contentStart; i < offset; i++)
        {
            var b = source[i];
            if (b == (byte)'\n' || (b == (byte)'\r' && (i + 1 >= source.Length || source[i + 1] != (byte)'\n')))
            {
                line++;
                lineStart = i + 1;
            }
        }

        var column = 1;
        for (var i = lineStart; i < offset; i++)
        {
            var b = source[i];
            if ((b & 0xC0) != 0x80)
            {
                column += b >= 0xF0 ? 2 : 1;
            }
        }

        return (line, column);
    }
}

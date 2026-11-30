using System;

namespace AmberIndex.Reading;

/// <summary>
/// Converts byte offsets in a document's source to the line and column a <see cref="TokenError"/> reports, in
/// one forward pass: offsets must come in ascending order, and each source byte is examined at most once, so a
/// file with many findings costs one scan.
/// </summary>
internal sealed class TextPosition
{
    private readonly byte[] source;
    private int position;
    private int line = 1;
    private int column = 1;

    /// <summary>Starts at <paramref name="contentStart"/>, so a BOM before it is not a column.</summary>
    public TextPosition(byte[] source, int contentStart)
    {
        this.source = source;
        position = contentStart;
    }

    /// <summary>Gets the number of source bytes examined so far; never more than the source length.</summary>
    public long BytesScanned { get; private set; }

    /// <summary>Converts one offset with a fresh converter.</summary>
    public static (int Line, int Column) FromOffset(byte[] source, int contentStart, int offset) =>
        new TextPosition(source, contentStart).MoveTo(offset);

    /// <summary>
    /// Returns the 1-based line and the 1-based column in UTF-16 code units of <paramref name="offset"/>, which
    /// must not be before the previous one. Lines break at LF, CR and CRLF.
    /// </summary>
    public (int Line, int Column) MoveTo(int offset)
    {
        if (offset < position)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), "Offsets must be converted in ascending order.");
        }

        for (var i = position; i < offset; i++)
        {
            var b = source[i];
            if (b == (byte)'\n' || (b == (byte)'\r' && (i + 1 >= source.Length || source[i + 1] != (byte)'\n')))
            {
                line++;
                column = 1;
            }
            else if ((b & 0xC0) != 0x80)
            {
                // Each sequence is one UTF-16 code unit, except a 4-byte one, which is a surrogate pair. The CR of
                // a CRLF counts as a column, so a position on its LF stays on the same line.
                column += b >= 0xF0 ? 2 : 1;
            }
        }

        BytesScanned += offset - position;
        position = offset;
        return (line, column);
    }
}

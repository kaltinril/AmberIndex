namespace AmberIndex.Reading;

/// <summary>A range of bytes in a document's source, offsets counted from the first byte of the source, BOM included.</summary>
internal readonly struct TextSpan
{
    public TextSpan(int start, int length)
    {
        Start = start;
        Length = length;
    }

    public int Start { get; }

    public int Length { get; }

    public int End => Start + Length;

    public static TextSpan FromBounds(int start, int end) => new(start, end - start);
}

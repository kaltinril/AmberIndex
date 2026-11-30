using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>One replacement in a document's text: the bytes of <see cref="Span"/> become <see cref="Text"/>.</summary>
internal readonly struct Splice
{
    public Splice(TextSpan span, byte[] text)
    {
        Span = span;
        Text = text;
    }

    /// <summary>Creates a splice that inserts <paramref name="text"/> at <paramref name="offset"/>.</summary>
    public static Splice Insert(int offset, byte[] text) => new(new TextSpan(offset, 0), text);

    /// <summary>Creates a splice that removes the bytes from <paramref name="start"/> up to <paramref name="end"/>.</summary>
    public static Splice Remove(int start, int end) => new(TextSpan.FromBounds(start, end), []);

    public TextSpan Span { get; }

    public byte[] Text { get; }
}

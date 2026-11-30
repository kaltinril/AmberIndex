using System;
using System.Text;

namespace AmberIndex;

/// <summary>
/// The exact UTF-8 source text of a token's value, as the file holds it: number lexemes (<c>1.50</c>),
/// string escapes, inner whitespace and, in lenient files, comments and trailing commas.
/// </summary>
/// <remarks>
/// <para>
/// A view over the document's source buffer, which is never modified, so reading <see cref="Utf8"/> or
/// <see cref="Kind"/> allocates nothing and a value stays valid after later edits and reloads.
/// </para>
/// <para>
/// To get a <c>System.Text.Json</c> element, parse <see cref="Utf8"/> with
/// <c>JsonCommentHandling.Skip</c> and <c>AllowTrailingCommas</c>, because lenient text may hold
/// comments or trailing commas, and clone the root element before disposing the document.
/// </para>
/// <para>
/// <c>default(RawTokenValue)</c> holds no value: <see cref="Utf8"/> is empty, <see cref="Type"/> is
/// <see langword="null"/>, <see cref="GetRawText"/> returns an empty string and <see cref="Kind"/> throws.
/// </para>
/// </remarks>
public readonly struct RawTokenValue
{
    private readonly byte[]? _source;
    private readonly int _start;
    private readonly int _length;
    private readonly RawValueKind _kind;

    /// <summary>Creates a view over <paramref name="length"/> bytes of <paramref name="source"/>.</summary>
    /// <param name="source">
    /// A buffer that nobody writes to after this call (OM 2: document versions are copy-on-write). The
    /// value keeps a reference to it instead of copying.
    /// </param>
    /// <param name="start">Offset of the value's first byte.</param>
    /// <param name="length">Byte length of the value.</param>
    /// <param name="type">The <c>$type</c> string as written, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The slice does not start with a JSON value.</exception>
    internal RawTokenValue(byte[] source, int start, int length, string? type)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (start < 0 || start > source.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(start));
        }

        if (length < 0 || length > source.Length - start)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        _source = source;
        _start = start;
        _length = length;
        _kind = Classify(source, start, length);
        Type = type;
    }

    /// <summary>Gets the value's UTF-8 bytes, without copying.</summary>
    public ReadOnlyMemory<byte> Utf8 => _source is null ? default : new ReadOnlyMemory<byte>(_source, _start, _length);

    /// <summary>Gets the JSON kind of the value, from its first byte after any leading whitespace.</summary>
    /// <exception cref="InvalidOperationException">This is <c>default(RawTokenValue)</c>.</exception>
    public RawValueKind Kind => _source is null
        ? throw new InvalidOperationException("default(RawTokenValue) holds no value, so it has no kind.")
        : _kind;

    /// <summary>Gets the token's <c>$type</c> string as written, or <see langword="null"/> if it has none.</summary>
    public string? Type { get; }

    /// <summary>Returns the value's source text as a new string.</summary>
    /// <returns>The source text, or an empty string for <c>default(RawTokenValue)</c>.</returns>
    public string GetRawText() => _source is null ? string.Empty : Encoding.UTF8.GetString(_source, _start, _length);

    /// <summary>Returns the value's source text; the same as <see cref="GetRawText"/>.</summary>
    /// <returns>The source text, or an empty string for <c>default(RawTokenValue)</c>.</returns>
    public override string ToString() => GetRawText();

    // Skips only RFC 8259 insignificant whitespace: a value span from the reader never starts with a comment.
    private static RawValueKind Classify(byte[] source, int start, int length)
    {
        var end = start + length;
        for (var i = start; i < end; i++)
        {
            switch (source[i])
            {
                case (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r':
                    continue;
                case (byte)'{':
                    return RawValueKind.Object;
                case (byte)'[':
                    return RawValueKind.Array;
                case (byte)'"':
                    return RawValueKind.String;
                case (byte)'-' or (>= (byte)'0' and <= (byte)'9'):
                    return RawValueKind.Number;
                case (byte)'t':
                    return RawValueKind.True;
                case (byte)'f':
                    return RawValueKind.False;
                case (byte)'n':
                    return RawValueKind.Null;
                default:
                    throw new ArgumentException("The slice does not start with a JSON value.", nameof(source));
            }
        }

        throw new ArgumentException("The slice holds no JSON value.", nameof(source));
    }
}

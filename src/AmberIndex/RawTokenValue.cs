using System;
using System.Diagnostics;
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
/// Two values are equal when their bytes and <see cref="Type"/> are equal (ordinal), wherever the bytes
/// live. Text that differs only in whitespace or spelling (<c>1.50</c> and <c>1.5</c>) is not equal.
/// </para>
/// <para>
/// To get a <c>System.Text.Json</c> element, parse <see cref="Utf8"/> with
/// <c>JsonCommentHandling.Skip</c> and <c>AllowTrailingCommas</c>, because lenient text may hold
/// comments or trailing commas, and clone the root element before disposing the document.
/// </para>
/// <para>
/// <c>default(RawTokenValue)</c> holds no value: <see cref="Utf8"/> is empty, <see cref="Type"/> is
/// <see langword="null"/>, <see cref="GetRawText"/> returns an empty string and <see cref="Kind"/> throws.
/// A constructed value is never empty, so <c>Utf8.IsEmpty</c> is true only for <c>default</c>.
/// </para>
/// </remarks>
public readonly struct RawTokenValue : IEquatable<RawTokenValue>
{
    private readonly byte[]? _source;
    private readonly int _start;
    private readonly int _length;
    private readonly RawValueKind _kind;

    /// <summary>
    /// Creates a view over <paramref name="length"/> bytes of <paramref name="source"/>, classifying its
    /// kind. For tests and callers that do not already know the kind.
    /// </summary>
    /// <param name="source">
    /// A buffer that nobody writes to after this call (plan/done/phase-01-appendix/object-model.md section 2:
    /// document versions are copy-on-write). The value keeps a reference to it instead of copying, so it
    /// must never be a pooled or rented array.
    /// </param>
    /// <param name="start">Offset of the value's first byte.</param>
    /// <param name="length">Byte length of the value.</param>
    /// <param name="type">The effective <c>$type</c>, as <see cref="Type"/> describes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The slice is outside <paramref name="source"/>.</exception>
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

        if (!TryClassify(source, start, length, out var kind))
        {
            throw new ArgumentException("The slice does not start with a JSON value.", nameof(start));
        }

        _source = source;
        _start = start;
        _length = length;
        _kind = kind;
        Type = type;
    }

    /// <summary>
    /// Creates a view whose kind the caller (the tree builder) already knows. Never throws; the arguments
    /// are only checked by a debug assertion.
    /// </summary>
    /// <param name="source">
    /// A buffer that nobody writes to after this call; never a pooled or rented array (see the other
    /// constructor).
    /// </param>
    /// <param name="start">Offset of the value's first byte.</param>
    /// <param name="length">Byte length of the value.</param>
    /// <param name="kind">The value's kind, which must match its first significant byte.</param>
    /// <param name="type">The effective <c>$type</c>, as <see cref="Type"/> describes.</param>
    internal RawTokenValue(byte[] source, int start, int length, RawValueKind kind, string? type)
    {
        Debug.Assert(
            source is not null && start >= 0 && length >= 0 && start <= source.Length - length
                && TryClassify(source, start, length, out var actual) && actual == kind,
            "The slice must be inside the source and start with a JSON value of the given kind.");

        _source = source;
        _start = start;
        _length = length;
        _kind = kind;
        Type = type;
    }

    /// <summary>Gets the value's UTF-8 bytes, without copying.</summary>
    public ReadOnlyMemory<byte> Utf8 => _source is null ? default : new ReadOnlyMemory<byte>(_source, _start, _length);

    /// <summary>Gets the JSON kind of the value, from its first byte after any leading whitespace.</summary>
    /// <exception cref="InvalidOperationException">This is <c>default(RawTokenValue)</c>.</exception>
    public RawValueKind Kind => _source is null
        ? throw new InvalidOperationException("default(RawTokenValue) holds no value, so it has no kind.")
        : _kind;

    /// <summary>
    /// Gets the effective <c>$type</c> of the token this value belongs to (its own, inherited from a
    /// group, or from an alias target), spelled as written; <see langword="null"/> for a value that is not
    /// a token's <c>$value</c>, such as <c>$extensions</c> or an unknown member.
    /// </summary>
    public string? Type { get; }

    /// <summary>Compares two values; see <see cref="Equals(RawTokenValue)"/>.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> if the bytes and types are equal.</returns>
    public static bool operator ==(RawTokenValue left, RawTokenValue right) => left.Equals(right);

    /// <summary>Compares two values; see <see cref="Equals(RawTokenValue)"/>.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> if the bytes or types differ.</returns>
    public static bool operator !=(RawTokenValue left, RawTokenValue right) => !left.Equals(right);

    /// <summary>Returns the value's source text as a new string.</summary>
    /// <returns>The source text, or an empty string for <c>default(RawTokenValue)</c>.</returns>
    public string GetRawText() => _source is null ? string.Empty : Encoding.UTF8.GetString(_source, _start, _length);

    /// <summary>Returns the value's source text; the same as <see cref="GetRawText"/>.</summary>
    /// <returns>The source text, or an empty string for <c>default(RawTokenValue)</c>.</returns>
    public override string ToString() => GetRawText();

    /// <summary>
    /// Returns whether <paramref name="other"/> has the same bytes and the same <see cref="Type"/>
    /// (ordinal), whichever buffers hold them.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> if the bytes and types are equal.</returns>
    public bool Equals(RawTokenValue other) =>
        string.Equals(Type, other.Type, StringComparison.Ordinal) && Utf8.Span.SequenceEqual(other.Utf8.Span);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="RawTokenValue"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="RawTokenValue"/> with equal bytes and type.</returns>
    public override bool Equals(object? obj) => obj is RawTokenValue other && Equals(other);

    /// <summary>Returns a hash of the bytes and <see cref="Type"/>, consistent with <see cref="Equals(RawTokenValue)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Type, StringComparer.Ordinal);
        var bytes = Utf8.Span;
        hash.Add(bytes.Length);
        foreach (var b in bytes)
        {
            hash.Add(b);
        }

        return hash.ToHashCode();
    }

    // Skips only RFC 8259 insignificant whitespace: a value span from the reader never starts with a comment.
    private static bool TryClassify(byte[] source, int start, int length, out RawValueKind kind)
    {
        var end = start + length;
        for (var i = start; i < end; i++)
        {
            switch (source[i])
            {
                case (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r':
                    continue;
                case (byte)'{':
                    kind = RawValueKind.Object;
                    return true;
                case (byte)'[':
                    kind = RawValueKind.Array;
                    return true;
                case (byte)'"':
                    kind = RawValueKind.String;
                    return true;
                case (byte)'-' or (>= (byte)'0' and <= (byte)'9'):
                    kind = RawValueKind.Number;
                    return true;
                case (byte)'t':
                    kind = RawValueKind.True;
                    return true;
                case (byte)'f':
                    kind = RawValueKind.False;
                    return true;
                case (byte)'n':
                    kind = RawValueKind.Null;
                    return true;
                default:
                    kind = default;
                    return false;
            }
        }

        kind = default;
        return false;
    }
}

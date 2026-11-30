using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AmberIndex.Reading;

namespace AmberIndex;

/// <summary>One parsed DTCG token file, keeping its exact original bytes.</summary>
public sealed class TokenDocument
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UTF8Encoding ReplacingUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private TokenDocument(byte[] source, TokenError[] errors)
    {
        Source = source;
        Errors = Array.AsReadOnly(errors);
    }

    /// <summary>Gets the problems found while loading, in source order. Empty when there are none.</summary>
    /// <remarks>
    /// A document that is not well-formed UTF-8 JSON with an object at its root holds exactly one entry with
    /// <see cref="TokenErrorSeverity.Error"/>; its bytes are still kept unchanged.
    /// </remarks>
    public IReadOnlyList<TokenError> Errors { get; }

    // The exact input bytes, BOM included, in an exact-size array that is never mutated after construction.
    internal ReadOnlyMemory<byte> Source { get; }

    /// <summary>Loads a token file from a stream of UTF-8 JSON, with the default options.</summary>
    /// <param name="utf8Json">The stream, read from its current position to its end without seeking, so non-seekable streams work. It is not disposed.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="utf8Json"/> does not support reading.</exception>
    /// <exception cref="IOException">
    /// The stream is longer than the in-memory buffer can hold (about 2 GB). This is an environment or
    /// programmer error, not a <see cref="TokenError"/>.
    /// </exception>
    /// <remarks>An exception the stream throws while being read propagates unchanged.</remarks>
    public static TokenDocument Load(Stream utf8Json) => Load(utf8Json, new TokenLoadOptions());

    /// <summary>Loads a token file from a stream of UTF-8 JSON.</summary>
    /// <param name="utf8Json">The stream, read from its current position to its end without seeking, so non-seekable streams work. It is not disposed.</param>
    /// <param name="options">The load options.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="utf8Json"/> does not support reading.</exception>
    /// <exception cref="IOException">
    /// The stream is longer than the in-memory buffer can hold (about 2 GB). This is an environment or
    /// programmer error, not a <see cref="TokenError"/>.
    /// </exception>
    /// <remarks>An exception the stream throws while being read propagates unchanged.</remarks>
    public static TokenDocument Load(Stream utf8Json, TokenLoadOptions options)
    {
        if (utf8Json is null)
        {
            throw new ArgumentNullException(nameof(utf8Json));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (!utf8Json.CanRead)
        {
            throw new ArgumentException("The stream does not support reading.", nameof(utf8Json));
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = utf8Json.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, read);
        }

        return FromSource(buffer.ToArray(), options);
    }

    /// <summary>Loads a token file from a JSON string, with the default options.</summary>
    /// <param name="json">The JSON text. A leading U+FEFF is kept as a UTF-8 byte order mark.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    public static TokenDocument Load(string json) => Load(json, new TokenLoadOptions());

    /// <summary>Loads a token file from a JSON string.</summary>
    /// <param name="json">The JSON text. A leading U+FEFF is kept as a UTF-8 byte order mark.</param>
    /// <param name="options">The load options.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The string is encoded once as UTF-8. A string holding an unpaired surrogate has no UTF-8 form: it is
    /// reported as <see cref="TokenErrorKind.InvalidUtf8"/>, and the document keeps its UTF-8 encoding with
    /// each unpaired surrogate replaced by U+FFFD.
    /// </remarks>
    public static TokenDocument Load(string json, TokenLoadOptions options)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        try
        {
            return FromSource(StrictUtf8.GetBytes(json), options);
        }
        catch (EncoderFallbackException)
        {
            var source = ReplacingUtf8.GetBytes(json);
            var byteOffset = ReplacingUtf8.GetByteCount(json.Substring(0, IndexOfUnpairedSurrogate(json)));
            return new TokenDocument(source, [DocumentReader.UnpairedSurrogate(source, byteOffset)]);
        }
    }

    /// <summary>Loads a token file from UTF-8 JSON bytes, with the default options.</summary>
    /// <param name="utf8Json">The UTF-8 bytes, copied into the document. A leading UTF-8 byte order mark is kept.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    public static TokenDocument Load(ReadOnlySpan<byte> utf8Json) => Load(utf8Json, new TokenLoadOptions());

    /// <summary>Loads a token file from UTF-8 JSON bytes.</summary>
    /// <param name="utf8Json">The UTF-8 bytes, copied into the document. A leading UTF-8 byte order mark is kept.</param>
    /// <param name="options">The load options.</param>
    /// <returns>The loaded document. Problems in the content are reported in <see cref="Errors"/>, never thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static TokenDocument Load(ReadOnlySpan<byte> utf8Json, TokenLoadOptions options)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        return FromSource(utf8Json.ToArray(), options);
    }

    private static TokenDocument FromSource(byte[] source, TokenLoadOptions options) =>
        new(source, DocumentReader.Read(source, options.Strict));

    private static int IndexOfUnpairedSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return i;
            }
        }

        return -1;
    }
}

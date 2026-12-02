using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace AmberIndex.Internal;

/// <summary>
/// Decodes JSON strings and property names without the exception <see cref="Utf8JsonReader.GetString"/> throws for an
/// escaped unpaired surrogate (<c>"\ud800"</c>): valid JSON grammar, already past the UTF-8 check, but no text.
/// </summary>
/// <remarks>
/// A file can hold a million such strings, and one caught exception each costs seconds in all, so the escaped bytes are
/// scanned first: one pass over the string's own bytes, only for a string that holds an escape.
/// </remarks>
internal static class JsonStrings
{
    /// <summary>
    /// Decodes the string or property name <paramref name="reader"/> is on; false, with no text, when its escapes hold an
    /// unpaired surrogate.
    /// </summary>
    public static bool TryGetString(ref Utf8JsonReader reader, [NotNullWhen(true)] out string? text)
    {
        if (!CanDecode(ref reader))
        {
            text = null;
            return false;
        }

        text = reader.GetString()!;
        return true;
    }

    /// <summary><see cref="TryGetString"/> with the empty string, not null, when the escapes hold an unpaired surrogate.</summary>
    public static bool TryGetStringOrEmpty(ref Utf8JsonReader reader, out string text)
    {
        var decoded = TryGetString(ref reader, out var value);
        text = value ?? string.Empty;
        return decoded;
    }

    /// <summary>
    /// Returns whether the string or property name <paramref name="reader"/> is on is <paramref name="utf8"/>; text with
    /// an unpaired surrogate is no text, so it equals nothing (<see cref="Utf8JsonReader.ValueTextEquals(ReadOnlySpan{byte})"/>
    /// throws for it).
    /// </summary>
    public static bool TextEquals(ref Utf8JsonReader reader, ReadOnlySpan<byte> utf8) =>
        CanDecode(ref reader) && reader.ValueTextEquals(utf8);

    /// <summary>Returns whether the string or property name <paramref name="reader"/> is on has text: no unpaired surrogate.</summary>
    public static bool CanDecode(ref Utf8JsonReader reader) => !(reader.ValueIsEscaped && HasUnpairedSurrogate(reader.ValueSpan));

    /// <summary>
    /// Returns whether the escaped bytes of a JSON string (without its quotes) hold a <c>\u</c> escape of a high surrogate
    /// not followed at once by one of a low surrogate, or of a low surrogate not preceded by one of a high surrogate. The
    /// bytes are valid JSON string content, so every escape is complete; a literal surrogate cannot occur in valid UTF-8.
    /// </summary>
    public static bool HasUnpairedSurrogate(ReadOnlySpan<byte> escaped)
    {
        var high = false;
        for (var i = 0; i < escaped.Length; i++)
        {
            if (escaped[i] != (byte)'\\')
            {
                if (high)
                {
                    return true;
                }

                continue;
            }

            if (escaped[i + 1] != (byte)'u')
            {
                if (high)
                {
                    return true;
                }

                i++;
                continue;
            }

            var code = (Hex(escaped[i + 2]) << 12) | (Hex(escaped[i + 3]) << 8) | (Hex(escaped[i + 4]) << 4) | Hex(escaped[i + 5]);
            i += 5;
            if (code is >= 0xD800 and <= 0xDBFF)
            {
                if (high)
                {
                    return true;
                }

                high = true;
            }
            else if (code is >= 0xDC00 and <= 0xDFFF)
            {
                if (!high)
                {
                    return true;
                }

                high = false;
            }
            else if (high)
            {
                return true;
            }
        }

        return high;
    }

    /// <summary>The value of one hex digit the JSON reader has already validated.</summary>
    public static int Hex(byte digit) => digit <= (byte)'9' ? digit - '0' : (digit | 0x20) - 'a' + 10;
}

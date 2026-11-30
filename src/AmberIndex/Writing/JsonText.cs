using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace AmberIndex.Writing;

/// <summary>Why <see cref="JsonText.TryReadRawValue"/> rejected a text.</summary>
internal enum RawTextProblem
{
    None,

    /// <summary>The text holds an unpaired surrogate, which UTF-8 cannot encode.</summary>
    UnpairedSurrogate,

    /// <summary>The text is not exactly one strict JSON value (RFC 8259: no comments, no trailing commas).</summary>
    NotOneValue,
}

/// <summary>
/// New JSON text for the writer: strings escaped only where JSON requires it, and raw values a caller supplies checked
/// and laid out with the document's line breaks. Identical on every target framework, since nothing here depends on the
/// runtime's encoders.
/// </summary>
/// <remarks>
/// Not <see cref="Utf8JsonWriter"/>: its encoders escape every non-ASCII character by default and surrogate pairs even
/// when relaxed, so a name or description written in another script, or with an emoji, would not look like the text
/// around it.
/// </remarks>
internal static class JsonText
{
    private const string HexDigits = "0123456789abcdef";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Appends <paramref name="value"/> as a JSON string: <c>"</c> and <c>\</c> escaped, control characters as
    /// <c>\n</c>, <c>\t</c> and the like (others as <c>\u001f</c>), everything else written as itself. Returns false,
    /// leaving <paramref name="builder"/> partly written, when the value holds an unpaired surrogate.
    /// </summary>
    public static bool TryAppendString(StringBuilder builder, string value)
    {
        builder.Append('"');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                default:
                    if (c < ' ')
                    {
                        builder.Append("\\u00").Append(HexDigits[c >> 4]).Append(HexDigits[c & 0xF]);
                    }
                    else if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                    {
                        builder.Append(c).Append(value[++i]);
                    }
                    else if (char.IsSurrogate(c))
                    {
                        return false;
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
        return true;
    }

    /// <summary>Returns <paramref name="value"/> as a JSON string, or null when it holds an unpaired surrogate.</summary>
    public static string? QuoteOrNull(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        return TryAppendString(builder, value) ? builder.ToString() : null;
    }

    /// <summary>Decodes UTF-8 the writer checked or built.</summary>
    public static string Text(byte[] utf8) => StrictUtf8.GetString(utf8);

    /// <summary>Encodes text the writer built, which holds no unpaired surrogate, as UTF-8.</summary>
    public static byte[] Utf8(string text) => StrictUtf8.GetBytes(text);

    /// <summary>
    /// Checks that <paramref name="json"/> is exactly one strict JSON value, and returns its UTF-8 text without the
    /// surrounding whitespace and with every line break inside it written as <paramref name="newline"/> (outside strings,
    /// which cannot hold a raw line break, every line break is whitespace). For a string value, <paramref name="text"/> is
    /// its unescaped content.
    /// </summary>
    public static RawTextProblem TryReadRawValue(string json, string newline, out byte[] utf8, out RawValueKind kind, out string? text)
    {
        utf8 = [];
        kind = default;
        text = null;
        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(json);
        }
        catch (EncoderFallbackException)
        {
            return RawTextProblem.UnpairedSurrogate;
        }

        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = Reading.DocumentReader.MaxDepth });
        try
        {
            if (!reader.Read())
            {
                return RawTextProblem.NotOneValue;
            }

            kind = KindOf(reader.TokenType);
            if (kind == RawValueKind.String)
            {
                text = DecodeOrNull(ref reader);
            }

            reader.Skip();
            if (reader.Read())
            {
                return RawTextProblem.NotOneValue;
            }
        }
        catch (JsonException)
        {
            return RawTextProblem.NotOneValue;
        }

        utf8 = Layout(bytes, newline);
        return RawTextProblem.None;
    }

    // An escaped unpaired surrogate (\ud800) is valid JSON with no string form; such a string is no alias.
    private static string? DecodeOrNull(ref Utf8JsonReader reader)
    {
        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static RawValueKind KindOf(JsonTokenType type) => type switch
    {
        JsonTokenType.StartObject => RawValueKind.Object,
        JsonTokenType.StartArray => RawValueKind.Array,
        JsonTokenType.String => RawValueKind.String,
        JsonTokenType.Number => RawValueKind.Number,
        JsonTokenType.True => RawValueKind.True,
        JsonTokenType.False => RawValueKind.False,
        _ => RawValueKind.Null,
    };

    // The value without its surrounding whitespace, every CRLF, CR or LF inside it written as newline.
    private static byte[] Layout(byte[] bytes, string newline)
    {
        var start = 0;
        var end = bytes.Length;
        while (IsWhitespace(bytes[start]))
        {
            start++;
        }

        while (IsWhitespace(bytes[end - 1]))
        {
            end--;
        }

        var result = new List<byte>(end - start);
        for (var i = start; i < end; i++)
        {
            var b = bytes[i];
            if (b is (byte)'\r' or (byte)'\n')
            {
                foreach (var c in newline)
                {
                    result.Add((byte)c);
                }

                i += b == (byte)'\r' && bytes[i + 1] == (byte)'\n' ? 1 : 0;
            }
            else
            {
                result.Add(b);
            }
        }

        return result.ToArray();
    }

    private static bool IsWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';
}

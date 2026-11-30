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

    /// <summary>Under <c>Strict</c>, an object in the value uses a member name twice.</summary>
    DuplicateName,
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
    /// Checks that <paramref name="json"/> is exactly one strict JSON value that adds no finding when read into a document,
    /// and lays it out for the writer: <paramref name="layout"/> is the value without its surrounding whitespace, with
    /// every line break written as <paramref name="newline"/>, blank lines and trailing spaces dropped, and each
    /// continuation line indented by its nesting depth, one <paramref name="indentUnit"/> per level. The caller prefixes
    /// every continuation line with the indent of the line the value starts on (<see cref="Indented"/>). For a string
    /// value, <paramref name="text"/> is its unescaped content.
    /// </summary>
    /// <remarks>
    /// Rejected, besides text that is not one strict JSON value: an unpaired surrogate, written or escaped, in a string or
    /// a member name (the reader reports an escaped one as <see cref="TokenErrorKind.InvalidUtf8"/>), and, under
    /// <paramref name="strict"/>, a member name used twice in one object (an error under <c>Strict</c>, D-07).
    /// </remarks>
    public static RawTextProblem TryReadRawValue(
        string json, string newline, string indentUnit, bool strict, out string layout, out RawValueKind kind, out string? text)
    {
        layout = string.Empty;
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
        var names = strict ? new List<HashSet<string>?>() : null;
        try
        {
            var first = true;
            while (reader.Read())
            {
                var type = reader.TokenType;
                if (first)
                {
                    kind = KindOf(type);
                    first = false;
                }

                switch (type)
                {
                    case JsonTokenType.StartObject:
                        names?.Add(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.StartArray:
                        names?.Add(null);
                        break;
                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        names?.RemoveAt(names.Count - 1);
                        break;
                    case JsonTokenType.PropertyName:
                        if (reader.ValueIsEscaped || names is not null)
                        {
                            if (DecodeOrNull(ref reader) is not { } name)
                            {
                                return RawTextProblem.UnpairedSurrogate;
                            }

                            if (names is not null && !names[names.Count - 1]!.Add(name))
                            {
                                return RawTextProblem.DuplicateName;
                            }
                        }

                        break;
                    case JsonTokenType.String:
                        var decoded = reader.ValueIsEscaped || kind == RawValueKind.String ? DecodeOrNull(ref reader) : string.Empty;
                        if (decoded is null)
                        {
                            return RawTextProblem.UnpairedSurrogate;
                        }

                        text = kind == RawValueKind.String ? decoded : null;
                        break;
                }
            }

            if (first)
            {
                return RawTextProblem.NotOneValue;
            }
        }
        catch (JsonException)
        {
            return RawTextProblem.NotOneValue;
        }

        layout = Layout(bytes, newline, indentUnit);
        return RawTextProblem.None;
    }

    /// <summary>Indents every continuation line of a <see cref="TryReadRawValue"/> layout by <paramref name="indent"/>.</summary>
    public static string Indented(string layout, string newline, string indent)
    {
        var at = indent.Length == 0 ? -1 : layout.IndexOf(newline, StringComparison.Ordinal);
        if (at < 0)
        {
            return layout;
        }

        var builder = new StringBuilder(layout.Length + (indent.Length * 4));
        var from = 0;
        for (; at >= 0; at = layout.IndexOf(newline, from, StringComparison.Ordinal))
        {
            builder.Append(layout, from, at + newline.Length - from).Append(indent);
            from = at + newline.Length;
        }

        return builder.Append(layout, from, layout.Length - from).ToString();
    }

    // An escaped unpaired surrogate (\ud800) is valid JSON with no string form.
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

    // The value without its surrounding whitespace. A line break can only stand between tokens (a JSON string holds none),
    // so each one ends a line, which is written again as newline plus one indent unit per container still open at the
    // next line's first token, one fewer when that token closes a container. One pass, no recursion.
    private static string Layout(byte[] bytes, string newline, string indentUnit)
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
        var depth = 0;
        var inString = false;
        for (var i = start; i < end; i++)
        {
            var b = bytes[i];
            if (inString)
            {
                result.Add(b);
                if (b == (byte)'\\')
                {
                    result.Add(bytes[++i]);
                }
                else if (b == (byte)'"')
                {
                    inString = false;
                }

                continue;
            }

            if (b is (byte)'\r' or (byte)'\n')
            {
                while (result.Count > 0 && result[result.Count - 1] is (byte)' ' or (byte)'\t')
                {
                    result.RemoveAt(result.Count - 1);
                }

                while (IsWhitespace(bytes[i + 1]))
                {
                    i++;
                }

                var level = bytes[i + 1] is (byte)'}' or (byte)']' ? depth - 1 : depth;
                Append(result, newline);
                for (var l = 0; l < level; l++)
                {
                    Append(result, indentUnit);
                }

                continue;
            }

            switch (b)
            {
                case (byte)'"':
                    inString = true;
                    break;
                case (byte)'{':
                case (byte)'[':
                    depth++;
                    break;
                case (byte)'}':
                case (byte)']':
                    depth--;
                    break;
            }

            result.Add(b);
        }

        return StrictUtf8.GetString(result.ToArray());
    }

    // Newlines and indent units are ASCII whitespace.
    private static void Append(List<byte> result, string ascii)
    {
        foreach (var c in ascii)
        {
            result.Add((byte)c);
        }
    }

    private static bool IsWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';
}

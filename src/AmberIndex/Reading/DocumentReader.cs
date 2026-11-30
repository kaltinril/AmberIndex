using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace AmberIndex.Reading;

/// <summary>
/// Checks a document's source bytes: encoding, UTF-8 well-formedness and JSON syntax, in one
/// <see cref="Utf8JsonReader"/> pass over the bytes after any BOM.
/// </summary>
internal static class DocumentReader
{
    /// <summary>The deepest nesting of objects and arrays that loads; the root object is level 1.</summary>
    internal const int MaxDepth = 64;

    private const string CommentMessage = "A comment is not standard JSON.";
    private const string TrailingCommaMessage = "A trailing comma is not standard JSON.";

    public static TokenError[] Read(byte[] source, bool strict)
    {
        var unsupported = UnsupportedEncodingName(source);
        if (unsupported is not null)
        {
            return [Fatal(TokenErrorKind.UnsupportedEncoding, $"The file is encoded as {unsupported}; token files must be UTF-8.", line: 1, column: 1)];
        }

        // Utf8JsonReader rejects a BOM, so it reads only the bytes after it; every offset stays relative to source.
        var contentStart = HasUtf8Bom(source) ? 3 : 0;

        var invalid = Utf8Validator.IndexOfInvalid(source);
        if (invalid >= 0)
        {
            return [Fatal(TokenErrorKind.InvalidUtf8, "The file is not valid UTF-8.", source, contentStart, invalid)];
        }

        var content = new ReadOnlySpan<byte>(source, contentStart, source.Length - contentStart);

        // The reader throws for input with no tokens at all; that is a missing root, not malformed JSON.
        if (IsJsonWhitespace(content))
        {
            return [MissingRootValue()];
        }

        return Parse(source, contentStart, strict);
    }

    /// <summary>The error for string input holding an unpaired surrogate at <paramref name="byteOffset"/> of its replacement-encoded bytes.</summary>
    public static TokenError UnpairedSurrogate(byte[] source, int byteOffset) =>
        Fatal(TokenErrorKind.InvalidUtf8, "The text contains an unpaired surrogate, which has no UTF-8 form.", source, HasUtf8Bom(source) ? 3 : 0, byteOffset);

    private static TokenError[] Parse(byte[] source, int contentStart, bool strict)
    {
        var content = new ReadOnlySpan<byte>(source, contentStart, source.Length - contentStart);
        var violations = strict ? new List<(int Offset, string Message)>() : null;

        // The reader's own limit sits one above ours, so the depth check below, not a JsonException, reports it.
        var reader = new Utf8JsonReader(content, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Allow,
            AllowTrailingCommas = true,
            MaxDepth = MaxDepth + 1,
        });

        var rootSeen = false;
        var previousEnd = 0;
        try
        {
            while (reader.Read())
            {
                var start = (int)reader.TokenStartIndex;
                switch (reader.TokenType)
                {
                    case JsonTokenType.Comment:
                        violations?.Add((start, CommentMessage));
                        continue;

                    case JsonTokenType.StartObject:
                    case JsonTokenType.StartArray:
                        if (reader.CurrentDepth >= MaxDepth)
                        {
                            return [Fatal(TokenErrorKind.NestingTooDeep, "Objects and arrays are nested more than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " levels deep.", source, contentStart, contentStart + start)];
                        }

                        break;

                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        if (violations is not null)
                        {
                            var comma = IndexOfCommaInGap(content, previousEnd, start);
                            if (comma >= 0)
                            {
                                violations.Add((comma, TrailingCommaMessage));
                            }
                        }

                        break;
                }

                if (!rootSeen)
                {
                    rootSeen = true;
                    if (reader.TokenType != JsonTokenType.StartObject)
                    {
                        return [Fatal(TokenErrorKind.MalformedJson, "The root value is not a JSON object; a token file's root must be an object.", source, contentStart, contentStart + start)];
                    }
                }

                previousEnd = start + TokenLength(ref reader);
            }
        }
        catch (JsonException exception)
        {
            var offset = OffsetOfReaderPosition(content, exception.LineNumber ?? 0, exception.BytePositionInLine ?? 0);
            var message = offset >= content.Length
                ? "The JSON ends before the document is complete."
                : "The text is not valid JSON at this position.";
            return [Fatal(TokenErrorKind.MalformedJson, message, source, contentStart, contentStart + offset)];
        }

        if (!rootSeen)
        {
            return [MissingRootValue()];
        }

        if (violations is null || violations.Count == 0)
        {
            return [];
        }

        // A trailing comma is found at its closing bracket, after any comment that follows it.
        violations.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        var errors = new TokenError[violations.Count];
        var position = new TextPosition(source, contentStart);
        for (var i = 0; i < errors.Length; i++)
        {
            var (line, column) = position.MoveTo(contentStart + violations[i].Offset);
            errors[i] = new TokenError(TokenErrorKind.StrictJsonViolation, TokenErrorSeverity.Error, path: null, violations[i].Message, line, column);
        }

        return errors;
    }

    // Spans end at TokenStartIndex plus the value length (plus the quotes of strings and names), never at
    // BytesConsumed, which includes the colon after a name.
    private static int TokenLength(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String or JsonTokenType.PropertyName => reader.ValueSpan.Length + 2,
        JsonTokenType.StartObject or JsonTokenType.EndObject or JsonTokenType.StartArray or JsonTokenType.EndArray => 1,
        _ => reader.ValueSpan.Length,
    };

    // The gap between two tokens holds only whitespace, commas, colons and comments the reader has accepted.
    private static int IndexOfCommaInGap(ReadOnlySpan<byte> content, int from, int to)
    {
        var i = from;
        while (i < to)
        {
            var b = content[i];
            if (b == (byte)',')
            {
                return i;
            }

            if (b == (byte)'/' && i + 1 < to && content[i + 1] == (byte)'/')
            {
                i += 2;
                while (i < to && content[i] != (byte)'\n' && content[i] != (byte)'\r')
                {
                    i++;
                }

                continue;
            }

            if (b == (byte)'/' && i + 1 < to && content[i + 1] == (byte)'*')
            {
                i += 2;
                while (i + 1 < to && !(content[i] == (byte)'*' && content[i + 1] == (byte)'/'))
                {
                    i++;
                }

                i += 2;
                continue;
            }

            i++;
        }

        return -1;
    }

    // The reader counts lines by LF only and positions in bytes from the start of that line.
    private static int OffsetOfReaderPosition(ReadOnlySpan<byte> content, long lineNumber, long bytePositionInLine)
    {
        long line = 0;
        var lineStart = 0;
        for (var i = 0; i < content.Length && line < lineNumber; i++)
        {
            if (content[i] == (byte)'\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (int)Math.Min(lineStart + bytePositionInLine, content.Length);
    }

    private static string? UnsupportedEncodingName(byte[] source)
    {
        if (source.Length >= 4 && source[0] == 0xFF && source[1] == 0xFE && source[2] == 0x00 && source[3] == 0x00)
        {
            return "UTF-32 little-endian";
        }

        if (source.Length >= 4 && source[0] == 0x00 && source[1] == 0x00 && source[2] == 0xFE && source[3] == 0xFF)
        {
            return "UTF-32 big-endian";
        }

        if (source.Length >= 2 && source[0] == 0xFF && source[1] == 0xFE)
        {
            return "UTF-16 little-endian";
        }

        if (source.Length >= 2 && source[0] == 0xFE && source[1] == 0xFF)
        {
            return "UTF-16 big-endian";
        }

        return null;
    }

    private static bool HasUtf8Bom(byte[] source) =>
        source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF;

    private static bool IsJsonWhitespace(ReadOnlySpan<byte> content)
    {
        foreach (var b in content)
        {
            if (b != (byte)' ' && b != (byte)'\t' && b != (byte)'\n' && b != (byte)'\r')
            {
                return false;
            }
        }

        return true;
    }

    private static TokenError MissingRootValue() =>
        new(TokenErrorKind.MissingRootValue, TokenErrorSeverity.Error, path: null, "The file contains no JSON value; a token file needs a root object.", line: 0, column: 0);

    private static TokenError Fatal(TokenErrorKind kind, string message, byte[] source, int contentStart, int offset)
    {
        var (line, column) = TextPosition.FromOffset(source, contentStart, offset);
        return Fatal(kind, message, line, column);
    }

    private static TokenError Fatal(TokenErrorKind kind, string message, int line, int column) =>
        new(kind, TokenErrorSeverity.Error, path: null, message, line, column);
}

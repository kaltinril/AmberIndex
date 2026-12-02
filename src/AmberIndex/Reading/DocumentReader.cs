using System;
using System.Globalization;
using System.Text.Json;

namespace AmberIndex.Reading;

/// <summary>
/// Reads a document's source bytes: checks encoding, UTF-8 well-formedness and JSON syntax, and builds the document
/// tree, in one <see cref="Utf8JsonReader"/> pass over the bytes after any BOM.
/// </summary>
internal static class DocumentReader
{
    /// <summary>The deepest nesting of objects and arrays that loads; the root object is level 1.</summary>
    internal const int MaxDepth = 64;

    private const string CommentMessage = "A comment is not standard JSON.";
    private const string TrailingCommaMessage = "A trailing comma is not standard JSON.";

    /// <summary>Returns the findings in source order, and the root group; the root is null when the document cannot be read.</summary>
    public static (TokenError[] Errors, ObjectNode? Root) Read(byte[] source, bool strict, long maxFileSize)
    {
        if (source.Length > maxFileSize)
        {
            return ([Fatal(TokenErrorKind.FileTooLarge, FileTooLargeMessage(source.Length, maxFileSize), line: 1, column: 1)], null);
        }

        var unsupported = UnsupportedEncodingName(source);
        if (unsupported is not null)
        {
            return ([Fatal(TokenErrorKind.UnsupportedEncoding, $"The file is encoded as {unsupported}; token files must be UTF-8.", line: 1, column: 1)], null);
        }

        // Utf8JsonReader rejects a BOM, so it reads only the bytes after it; every offset stays relative to source.
        var contentStart = BomLength(source);

        var invalid = Utf8Validator.IndexOfInvalid(source);
        if (invalid >= 0)
        {
            return ([Fatal(TokenErrorKind.InvalidUtf8, "The file is not valid UTF-8.", source, contentStart, invalid)], null);
        }

        var content = new ReadOnlySpan<byte>(source, contentStart, source.Length - contentStart);

        // The reader throws for input with no tokens at all; that is a missing root, not malformed JSON.
        if (IsJsonWhitespace(content))
        {
            return ([MissingRootValue()], null);
        }

        return Parse(source, contentStart, strict);
    }

    private static string FileTooLargeMessage(long size, long limit) =>
        "The file is " + size.ToString("N0", CultureInfo.InvariantCulture) + " bytes, more than the " + limit.ToString("N0", CultureInfo.InvariantCulture)
        + " bytes TokenLoadOptions.MaxFileSize allows, so nothing in it is read; raise the option to read it.";

    /// <summary>The error for string input holding an unpaired surrogate at <paramref name="byteOffset"/> of its replacement-encoded bytes.</summary>
    public static TokenError UnpairedSurrogate(byte[] source, int byteOffset) =>
        Fatal(TokenErrorKind.InvalidUtf8, "The text contains an unpaired surrogate, which has no UTF-8 form.", source, BomLength(source), byteOffset);

    /// <summary>The 1-based line and UTF-16 column of a byte offset in a document's source, as a <see cref="TokenError"/> reports it.</summary>
    public static (int Line, int Column) PositionOf(byte[] source, int offset) =>
        TextPosition.FromOffset(source, BomLength(source), offset);

    private static (TokenError[] Errors, ObjectNode? Root) Parse(byte[] source, int contentStart, bool strict)
    {
        var content = new ReadOnlySpan<byte>(source, contentStart, source.Length - contentStart);
        var errors = new ErrorCollector(strict);
        var tree = new TreeBuilder(source, contentStart, errors);

        // The reader's own limit sits one above ours, so the depth check below, not a JsonException, reports it.
        var reader = new Utf8JsonReader(content, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Allow,
            AllowTrailingCommas = true,
            MaxDepth = MaxDepth + 1,
        });

        var rootSeen = false;
        var previousEnd = 0;
        var previous = JsonTokenType.None;
        var previousInContainer = false;
        var commentInGap = false;
        try
        {
            while (reader.Read())
            {
                var start = (int)reader.TokenStartIndex;
                if (reader.TokenType == JsonTokenType.Comment)
                {
                    if (strict)
                    {
                        errors.Add(TokenErrorKind.StrictJsonViolation, contentStart + start, tree.EnclosingOwner, CommentMessage);
                    }

                    commentInGap = true;
                    continue;
                }

                // With comments read as tokens, Utf8JsonReader does not check the comma or the value across a comment
                // (upstream_outstanding_issues.md), so after one the gap is checked here.
                if (commentInGap)
                {
                    var misplaced = MisplacedOffset(content, previous, previousInContainer, previousEnd, start, reader.TokenType);
                    if (misplaced >= 0)
                    {
                        return ([Fatal(TokenErrorKind.MalformedJson, "The text is not valid JSON at this position.", source, contentStart, contentStart + misplaced)], null);
                    }

                    commentInGap = false;
                }

                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                    case JsonTokenType.StartArray:
                        if (reader.CurrentDepth >= MaxDepth)
                        {
                            return ([Fatal(TokenErrorKind.NestingTooDeep, "Objects and arrays are nested more than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " levels deep.", source, contentStart, contentStart + start)], null);
                        }

                        break;

                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        if (strict)
                        {
                            var comma = IndexOfCommaInGap(content, previousEnd, start);
                            if (comma >= 0)
                            {
                                errors.Add(TokenErrorKind.StrictJsonViolation, contentStart + comma, tree.EnclosingOwner, TrailingCommaMessage);
                            }
                        }

                        break;
                }

                if (!rootSeen)
                {
                    rootSeen = true;
                    if (reader.TokenType != JsonTokenType.StartObject)
                    {
                        return ([Fatal(TokenErrorKind.MalformedJson, "The root value is not a JSON object; a token file's root must be an object.", source, contentStart, contentStart + start)], null);
                    }
                }

                tree.Add(ref reader, start);

                previous = reader.TokenType;
                previousInContainer = reader.CurrentDepth > 0;
                previousEnd = start + TokenLength(ref reader);
            }
        }
        catch (JsonException exception)
        {
            var offset = OffsetOfReaderPosition(content, exception.LineNumber ?? 0, exception.BytePositionInLine ?? 0);

            // A string after a comment is read as a name, so the reader can throw at its missing colon before the gap
            // check sees it; the wrong token, found by the same rules, comes first.
            if (commentInGap)
            {
                var next = IndexOfNextToken(content, previousEnd);
                if (next < content.Length)
                {
                    var nextType = content[next] switch
                    {
                        (byte)'}' => JsonTokenType.EndObject,
                        (byte)']' => JsonTokenType.EndArray,
                        _ => JsonTokenType.String,
                    };
                    var misplaced = MisplacedOffset(content, previous, previousInContainer, previousEnd, next, nextType);
                    if (misplaced >= 0 && misplaced < offset)
                    {
                        offset = misplaced;
                    }
                }
            }

            var message = offset >= content.Length
                ? "The JSON ends before the document is complete."
                : "The text is not valid JSON at this position.";
            return ([Fatal(TokenErrorKind.MalformedJson, message, source, contentStart, contentStart + offset)], null);
        }

        if (!rootSeen)
        {
            return ([MissingRootValue()], null);
        }

        // Findings come out of order (a trailing comma is found at its closing bracket, an object's member findings when
        // it closes); the collector sorts them.
        return (errors.ToErrors(source, contentStart), tree.Root);
    }

    // Spans end at TokenStartIndex plus the value length (plus the quotes of strings and names), never at
    // BytesConsumed, which includes the colon after a name.
    internal static int TokenLength(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String or JsonTokenType.PropertyName => reader.ValueSpan.Length + 2,
        JsonTokenType.StartObject or JsonTokenType.EndObject or JsonTokenType.StartArray or JsonTokenType.EndArray => 1,
        _ => reader.ValueSpan.Length,
    };

    /// <summary>The kind of the value whose first token <paramref name="type"/> is.</summary>
    internal static RawValueKind ValueKindOf(JsonTokenType type) => type switch
    {
        JsonTokenType.StartObject => RawValueKind.Object,
        JsonTokenType.StartArray => RawValueKind.Array,
        JsonTokenType.String => RawValueKind.String,
        JsonTokenType.Number => RawValueKind.Number,
        JsonTokenType.True => RawValueKind.True,
        JsonTokenType.False => RawValueKind.False,
        _ => RawValueKind.Null,
    };

    // The offset of what makes a gap holding a comment invalid, or -1: after a name only a value may follow, with no comma
    // before it; after a value inside a container, a comma must come before anything but the closing bracket. The reader
    // still checks a comma after an opening bracket and anything after the root.
    private static int MisplacedOffset(ReadOnlySpan<byte> content, JsonTokenType previous, bool previousInContainer, int gapStart, int next, JsonTokenType nextType)
    {
        var nextCloses = nextType is JsonTokenType.EndObject or JsonTokenType.EndArray;
        switch (previous)
        {
            case JsonTokenType.None:
            case JsonTokenType.StartObject:
            case JsonTokenType.StartArray:
                return -1;

            case JsonTokenType.PropertyName:
                var comma = IndexOfCommaInGap(content, gapStart, next);
                if (comma >= 0)
                {
                    return comma;
                }

                return nextCloses || nextType == JsonTokenType.PropertyName ? next : -1;

            default:
                if (!previousInContainer || nextCloses)
                {
                    return -1;
                }

                return IndexOfCommaInGap(content, gapStart, next) >= 0 ? -1 : next;
        }
    }

    // The gap between two tokens holds only whitespace, commas, colons and comments the reader has accepted.
    internal static int IndexOfCommaInGap(ReadOnlySpan<byte> content, int from, int to)
    {
        var i = from;
        while (i < to)
        {
            var b = content[i];
            if (b == (byte)',')
            {
                return i;
            }

            var end = EndOfComment(content, i, to);
            i = end > i ? end : i + 1;
        }

        return -1;
    }

    // The first byte at or after from that is not whitespace, a comma, a colon or a comment; the length when none is.
    private static int IndexOfNextToken(ReadOnlySpan<byte> content, int from)
    {
        var i = from;
        while (i < content.Length)
        {
            var end = EndOfComment(content, i, content.Length);
            if (end > i)
            {
                i = end;
                continue;
            }

            if (content[i] is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)',' or (byte)':'))
            {
                return i;
            }

            i++;
        }

        return content.Length;
    }

    // The offset after the comment that starts at i, capped at to; i when no comment starts there.
    internal static int EndOfComment(ReadOnlySpan<byte> content, int i, int to)
    {
        if (content[i] != (byte)'/' || i + 1 >= to)
        {
            return i;
        }

        if (content[i + 1] == (byte)'/')
        {
            i += 2;
            while (i < to && content[i] != (byte)'\n' && content[i] != (byte)'\r')
            {
                i++;
            }

            return i;
        }

        if (content[i + 1] == (byte)'*')
        {
            i += 2;
            while (i + 1 < to && !(content[i] == (byte)'*' && content[i + 1] == (byte)'/'))
            {
                i++;
            }

            return Math.Min(i + 2, to);
        }

        return i;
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

    /// <summary>The length of the UTF-8 byte order mark <paramref name="source"/> starts with: 3, or 0 when it has none.</summary>
    internal static int BomLength(byte[] source) =>
        source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;

    /// <summary>Whether <paramref name="b"/> is RFC 8259 insignificant whitespace.</summary>
    internal static bool IsJsonWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r';

    private static bool IsJsonWhitespace(ReadOnlySpan<byte> content)
    {
        foreach (var b in content)
        {
            if (!IsJsonWhitespace(b))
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

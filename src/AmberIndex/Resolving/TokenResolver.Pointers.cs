// Pointer navigation: reading a JSON value once into a container index, stepping a pointer segment by segment through
// a token's value, and finding the token a pointer or a path names.
using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Internal;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

internal static partial class TokenResolver
{
    // A {"$ref": "..."} object whose one member is a string $ref (matrix A07 (2)): its pointer text and where the string
    // starts. Any other object is ordinary content.
    internal static bool TryReadRefObject(ReadOnlySpan<byte> utf8, int offset, out string pointer, out TextSpan pointerSpan)
    {
        pointer = string.Empty;
        pointerSpan = default;
        var reader = new Utf8JsonReader(utf8, ValueReading);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject
            || !reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !JsonStrings.TextEquals(ref reader, "$ref"u8)
            || !reader.Read() || reader.TokenType != JsonTokenType.String)
        {
            return false;
        }

        pointerSpan = new TextSpan(offset + (int)reader.TokenStartIndex, reader.ValueSpan.Length + 2);

        // An escaped unpaired surrogate: the loader reported it; such text names nothing.
        if (!JsonStrings.TryGetString(ref reader, out var text))
        {
            return false;
        }

        pointer = text;
        return reader.Read() && reader.TokenType == JsonTokenType.EndObject;
    }

    private static void Locate(ref Utf8JsonReader reader, int offset, out TextSpan span, out RawValueKind kind)
    {
        var start = offset + (int)reader.TokenStartIndex;
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                kind = reader.TokenType == JsonTokenType.StartObject ? RawValueKind.Object : RawValueKind.Array;
                var copy = reader;
                copy.Skip();
                span = TextSpan.FromBounds(start, offset + (int)copy.TokenStartIndex + 1);
                return;
            case JsonTokenType.String:
                kind = RawValueKind.String;
                span = new TextSpan(start, reader.ValueSpan.Length + 2);
                return;
            default:
                kind = reader.TokenType switch
                {
                    JsonTokenType.Number => RawValueKind.Number,
                    JsonTokenType.True => RawValueKind.True,
                    JsonTokenType.False => RawValueKind.False,
                    _ => RawValueKind.Null,
                };
                span = new TextSpan(start, reader.ValueSpan.Length);
                return;
        }
    }

    // RFC 6901: "0", or digits with no leading zero; "-" names nothing to read.
    private static bool TryParseIndex(string segment, out int index)
    {
        index = 0;
        if (segment.Length == 0 || segment.Length > 9 || (segment[0] == '0' && segment.Length > 1))
        {
            return false;
        }

        foreach (var c in segment)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }

            index = (index * 10) + (c - '0');
        }

        return true;
    }

    // The parsers have already read the string; only an escaped unpaired surrogate fails here, and it is no alias.
    private static bool TryReadString(ReadOnlySpan<byte> utf8, out string text)
    {
        var reader = new Utf8JsonReader(utf8);
        reader.Read();
        if (JsonStrings.TryGetString(ref reader, out var decoded))
        {
            text = decoded;
            return true;
        }

        text = string.Empty;
        return false;
    }

    /// <summary>The members (the last of each name, D-07) or elements of one object or array, read once.</summary>
    private sealed class ContainerIndex
    {
        public Dictionary<string, (TextSpan Span, RawValueKind Kind)>? Members { get; set; }

        public List<(TextSpan Span, RawValueKind Kind)>? Elements { get; set; }
    }

    private sealed partial class Walker
    {
        // What a pointer names: the token it starts from and the segments after it, or why it names nothing.
        private (ResolvedToken? Token, IReadOnlyList<string> Segments, TokenErrorKind Kind, string Message) Point(string pointer)
        {
            if (!JsonPointer.TryParse(pointer, out var segments, out var syntax))
            {
                return syntax == PathSyntaxError.ExternalReference
                    ? (null, [], TokenErrorKind.ExternalReference, External)
                    : (null, [], TokenErrorKind.InvalidPointer, BadPointer);
            }

            var target = JsonPointer.ToTarget(segments);
            var (named, problem) = Find(target);
            return named is null
                ? (null, [], problem, problem == TokenErrorKind.MissingPointerTarget ? MissingLocation : NotToken)
                : (named, target.Tail, default, string.Empty);
        }

        // What a pointer names in the merged view, by object model section 3: a token (its value, read whole or walked by the
        // tail), or why not.
        private (ResolvedToken? Token, TokenErrorKind Problem) Find(JsonPointerTarget target)
        {
            switch (target.Kind)
            {
                case JsonPointerTargetKind.Node:
                    return Walk(target.Path, valueOf: false);
                case JsonPointerTargetKind.Value:
                    return Walk(target.Path, valueOf: true);
                case JsonPointerTargetKind.Metadata:
                    return (null, TokenErrorKind.PointerTargetNotToken);
                default:
                    return (null, !string.IsNullOrEmpty(target.Prefix.Text) && Reaches(target.Prefix)
                        ? TokenErrorKind.PointerTargetNotToken
                        : TokenErrorKind.MissingPointerTarget);
            }
        }

        // Walks a path name by name. A token met before the end means the pointer goes into data inside it; a written member
        // that is not a token or group is other data; a missing name is a missing location. A group at the end is not a
        // token, and has no $value to point into.
        private (ResolvedToken? Token, TokenErrorKind Problem) Walk(TokenPath path, bool valueOf)
        {
            var group = resolved.Root;
            ResolvedToken? token = null;
            foreach (var segment in path.Segments)
            {
                if (token is not null || group is null)
                {
                    return (null, TokenErrorKind.PointerTargetNotToken);
                }

                if (group.Find(segment) is not { } entry)
                {
                    var data = group.Local?.HasData(segment.ToString()) == true;
                    return (null, data && !valueOf ? TokenErrorKind.PointerTargetNotToken : TokenErrorKind.MissingPointerTarget);
                }

                token = entry.Token;
                group = entry.Group;
            }

            return token is not null
                ? (token, default)
                : (null, valueOf ? TokenErrorKind.MissingPointerTarget : TokenErrorKind.PointerTargetNotToken);
        }

        // Whether a path, walked name by name, reaches a token (before or at its end).
        private bool Reaches(TokenPath path)
        {
            var group = resolved.Root;
            foreach (var segment in path.Segments)
            {
                if (group?.Find(segment) is not { } entry)
                {
                    return false;
                }

                if (entry.Token is not null)
                {
                    return true;
                }

                group = entry.Group;
            }

            return false;
        }

        // RFC 6901: one step into an object member (the last of its name, D-07) or an array index. Each container is read
        // once, on the first step into it.
        private bool TryStep(ValueLocation at, string segment, out TextSpan span, out RawValueKind kind)
        {
            span = default;
            kind = default;
            if (at.Kind is not (RawValueKind.Object or RawValueKind.Array))
            {
                return false;
            }

            var key = Key(at.Holder.Layer, at.Span.Start);
            if (!containers.TryGetValue(key, out var index))
            {
                index = Read(at.Holder.Node.Bytes(at.Span), at.Span.Start, at.Kind);
                containers[key] = index;
            }

            if (index.Members is { } members)
            {
                if (members.TryGetValue(segment, out var member))
                {
                    (span, kind) = member;
                    return true;
                }

                return false;
            }

            if (TryParseIndex(segment, out var i) && i < index.Elements!.Count)
            {
                (span, kind) = index.Elements[i];
                return true;
            }

            return false;
        }

        private static ContainerIndex Read(ReadOnlySpan<byte> utf8, int offset, RawValueKind kind)
        {
            var index = new ContainerIndex();
            var reader = new Utf8JsonReader(utf8, ValueReading);
            reader.Read();
            if (kind == RawValueKind.Object)
            {
                var members = index.Members = new Dictionary<string, (TextSpan, RawValueKind)>(StringComparer.Ordinal);
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    // An escaped unpaired surrogate names nothing a pointer can spell.
                    JsonStrings.TryGetString(ref reader, out var name);
                    reader.Read();
                    if (name is not null)
                    {
                        Locate(ref reader, offset, out var span, out var memberKind);
                        members[name] = (span, memberKind);
                    }

                    reader.Skip();
                }

                return index;
            }

            var elements = index.Elements = [];
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                Locate(ref reader, offset, out var span, out var elementKind);
                elements.Add((span, elementKind));
                reader.Skip();
            }

            return index;
        }
    }
}

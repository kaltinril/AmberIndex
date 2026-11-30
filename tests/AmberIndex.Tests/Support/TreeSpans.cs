using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using AmberIndex.Reading;
using Shouldly;

namespace AmberIndex.Tests.Support;

/// <summary>
/// Checks every span the document tree records against the source bytes and against an independent route
/// (<see cref="JsonDocument"/> over each object's span): each key span slices exactly the quoted name, each value span
/// exactly the value text, each whole span runs from the key to the value, and members appear in source order with the
/// same names, duplicates included, that <see cref="JsonDocument"/> enumerates.
/// </summary>
internal static class TreeSpans
{
    private static readonly JsonDocumentOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Checks the whole tree; returns the number of members checked.</summary>
    public static int Check(TokenDocument document)
    {
        var source = document.Source.ToArray();
        var root = document.Root.ShouldNotBeNull("a document that loads has a tree");
        root.Path.ShouldBe(string.Empty);
        root.Kind.ShouldBe(NodeKind.Group);
        root.Holder.ShouldBeNull();
        return CheckNode(source, root);
    }

    private static int CheckNode(byte[] source, ObjectNode node)
    {
        var where = $"node '{node.Path}' at byte {node.Span.Start}";
        source[node.Span.Start].ShouldBe((byte)'{', where);
        source[node.Span.End - 1].ShouldBe((byte)'}', where);

        using var json = JsonDocument.Parse(new ReadOnlyMemory<byte>(source, node.Span.Start, node.Span.Length), Lenient);
        var properties = new List<JsonProperty>(json.RootElement.EnumerateObject());
        node.Members.Count.ShouldBe(properties.Count, $"{where}: members");

        var checkedMembers = 0;
        var previousEnd = node.Span.Start + 1;
        for (var i = 0; i < node.Members.Count; i++)
        {
            var member = node.Members[i];
            var property = properties[i];
            var at = $"{where}, member {i} '{member.Name}'";

            member.KeySpan.Start.ShouldBeGreaterThanOrEqualTo(previousEnd, $"{at}: source order");
            member.KeySpan.End.ShouldBeLessThanOrEqualTo(member.ValueSpan.Start, at);
            member.ValueSpan.End.ShouldBeLessThan(node.Span.End, at);
            previousEnd = member.ValueSpan.End;

            var key = Slice(source, member.KeySpan);
            key[0].ShouldBe((byte)'"', at);
            key[key.Length - 1].ShouldBe((byte)'"', at);
            if (member.IsNameDecoded)
            {
                JsonString(key).ShouldBe(member.Name, at);
                property.Name.ShouldBe(member.Name, at);
            }
            else
            {
                Encoding.UTF8.GetString(key, 1, key.Length - 2).ShouldBe(member.Name, at);
            }

            var value = Slice(source, member.ValueSpan);
            Encoding.UTF8.GetString(value).ShouldBe(property.Value.GetRawText(), $"{at}: value text");
            member.ValueKind.ShouldBe(KindOf(property.Value.ValueKind), at);
            (member.WholeSpan.Start, member.WholeSpan.End).ShouldBe((member.KeySpan.Start, member.ValueSpan.End), at);
            WithoutComments(source, member.KeySpan.End, member.ValueSpan.Start).Trim().ShouldBe(":", $"{at}: the gap between key and value");

            checkedMembers++;
            if (member.Node is { } child)
            {
                child.Holder.ShouldBeSameAs(member, at);
                child.Parent.ShouldBeSameAs(node, at);
                (child.Span.Start, child.Span.Length).ShouldBe((member.ValueSpan.Start, member.ValueSpan.Length), at);
                checkedMembers += CheckNode(source, child);
            }
        }

        if (node.RawValue is { } raw)
        {
            raw.Utf8.ToArray().ShouldBe(Slice(source, node.ValueMember!.ValueSpan), $"{where}: raw value");
        }

        return checkedMembers;
    }

    private static byte[] Slice(byte[] source, TextSpan span)
    {
        var slice = new byte[span.Length];
        Buffer.BlockCopy(source, span.Start, slice, 0, span.Length);
        return slice;
    }

    private static string JsonString(byte[] quoted)
    {
        using var json = JsonDocument.Parse(quoted);
        return json.RootElement.GetString()!;
    }

    private static RawValueKind KindOf(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => RawValueKind.Object,
        JsonValueKind.Array => RawValueKind.Array,
        JsonValueKind.String => RawValueKind.String,
        JsonValueKind.Number => RawValueKind.Number,
        JsonValueKind.True => RawValueKind.True,
        JsonValueKind.False => RawValueKind.False,
        JsonValueKind.Null => RawValueKind.Null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    // The gap with its comments removed; a key and its value are separated only by whitespace, one colon and comments.
    private static string WithoutComments(byte[] source, int from, int to)
    {
        var text = new StringBuilder();
        var i = from;
        while (i < to)
        {
            if (source[i] == (byte)'/' && i + 1 < to && source[i + 1] == (byte)'/')
            {
                while (i < to && source[i] != (byte)'\n' && source[i] != (byte)'\r')
                {
                    i++;
                }
            }
            else if (source[i] == (byte)'/' && i + 1 < to && source[i + 1] == (byte)'*')
            {
                i += 2;
                while (i + 1 < to && !(source[i] == (byte)'*' && source[i + 1] == (byte)'/'))
                {
                    i++;
                }

                i += 2;
            }
            else
            {
                text.Append((char)source[i]);
                i++;
            }
        }

        return text.ToString();
    }
}

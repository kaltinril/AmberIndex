using System;
using System.Collections.Generic;
using System.Text;
using AmberIndex.Internal;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenDocument
{
    // What a token set's rename or move needs of each of its layers (F03.7): the set holds every layer's edit lock while
    // it plans, checks and publishes, so all layers change together or none does (T03.7.3).
    internal object EditLock => editLock;

    internal DocumentState CurrentState => state;

    internal bool IsStrict => strict;

    internal int MaxAliasChainLength => maxAliasChainLength;

    internal long MaxFileSize => maxFileSize;

    // Publishes a version the set computed from CurrentState and checked, under this document's edit lock.
    internal void Publish(DocumentState next) => state = next;

    /// <summary>
    /// Returns this layer's text after <paramref name="relocation"/>, in <paramref name="edited"/>, or null there when the
    /// layer neither writes the item nor names it; or the reason it cannot be done.
    /// </summary>
    /// <remarks>
    /// Where the layer writes the item, its key is renamed, or its text is removed from its group and written into the new
    /// one (created here when this layer does not write it), indented for its new depth. Every reference in the layer that
    /// names the item or anything in it is rewritten (aliases where their token's type reads one, matrix A18; pointers;
    /// <c>$extends</c>). One splice batch, except a move into a group this layer must create beside the item, which removes
    /// first and writes into the re-read text. Comments stay where they are.
    /// </remarks>
    internal TokenError? Relocate(DocumentState current, Relocation relocation, ResolvedTokens before, int layer, out byte[]? edited)
    {
        edited = null;
        var path = relocation.From.Text;
        var node = FindNode(current.Root, path);
        if (node is not null)
        {
            for (var at = node; at.Holder is { } holder; at = at.Parent!)
            {
                if (holder.Supersedes is not null)
                {
                    return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The name of '{Excerpt.Of(at.Path)}' is written more than once in its group, so the edit to '{Excerpt.Of(path)}' cannot tell which to change.", holder.KeySpan.Start);
                }
            }
        }

        var rewrites = Rewrites(current, relocation, before, layer);
        if (rewrites is null)
        {
            return Unplaced(TokenErrorKind.InvalidUtf8, path, $"A reference to '{Excerpt.Of(path)}' cannot be rewritten: a name holds an unpaired surrogate.");
        }

        var source = current.Source;
        if (node is null)
        {
            edited = rewrites.Count == 0 ? null : TextSplice.Replace(source, Sorted(rewrites));
            return null;
        }

        var holderMember = node.Holder!;
        if (!relocation.IsMove)
        {
            if (node.Parent!.Find(relocation.NewName) is not null)
            {
                return Refusal(current, TokenErrorKind.DuplicateKey, path, $"'{Excerpt.Of(relocation.To.Text)}' already exists: its group already has a member with that name.", holderMember.KeySpan.Start);
            }

            if (JsonText.QuoteOrNull(relocation.NewName) is not { } key)
            {
                return Unplaced(TokenErrorKind.InvalidUtf8, path, "The new name holds an unpaired surrogate, which UTF-8 cannot encode.");
            }

            rewrites.Add(new Splice(holderMember.KeySpan, JsonText.Utf8(key)));
            edited = TextSplice.Replace(source, Sorted(rewrites));
            return null;
        }

        if (FindParent(current, relocation.To.Text, relocation.ToNames, out var group, out var depth) is { } refusal)
        {
            return refusal;
        }

        var quoted = new List<string>(relocation.ToNames.Length - depth - 1);
        for (var i = depth; i < relocation.ToNames.Length - 1; i++)
        {
            if (JsonText.QuoteOrNull(relocation.ToNames[i]) is not { } name)
            {
                return Unplaced(TokenErrorKind.InvalidUtf8, path, "A name on the new path holds an unpaired surrogate, which UTF-8 cannot encode.");
            }

            quoted.Add(name);
        }

        // The item's own text travels with its inner rewrites applied, and with the comment directly above it, which belongs
        // to it (accepted by default, 2026-11-30); the rest are splices of the layer.
        var parent = node.Parent!;
        var start = MemberWriter.CommentStart(source, parent, IndexOf(parent, holderMember));
        var end = holderMember.ValueSpan.End;
        var inside = new List<Splice>();
        var outside = new List<Splice>();
        foreach (var rewrite in rewrites)
        {
            if (rewrite.Span.Start >= start && rewrite.Span.End <= end)
            {
                inside.Add(new Splice(new TextSpan(rewrite.Span.Start - start, rewrite.Span.Length), rewrite.Text));
            }
            else
            {
                outside.Add(rewrite);
            }
        }

        var memberBytes = TextSplice.Replace(source.AsSpan(start, end - start).ToArray(), Sorted(inside));
        var oldIndent = MemberWriter.LineIndent(source, start);
        outside.AddRange(MemberWriter.Remove(source, parent, IndexOf(parent, holderMember)));
        if (group != parent)
        {
            outside.Add(Insertion(source, group!, quoted, memberBytes, oldIndent));
            edited = TextSplice.Replace(source, Sorted(outside));
            return null;
        }

        // The new group is created beside the item, in the group it leaves: remove first, then write into the re-read text.
        var removed = TextSplice.Replace(source, Sorted(outside));
        var (_, root) = DocumentReader.Read(removed, strict, maxFileSize);
        if (FindNode(root, string.Join(".", relocation.ToNames, 0, depth)) is not { } container)
        {
            return Unplaced(TokenErrorKind.PathNotFound, path, $"The group the item moves into is no longer found once the item is removed.");
        }

        edited = TextSplice.Replace(removed, [Insertion(removed, container, quoted, memberBytes, oldIndent)]);
        return null;
    }

    // The splice that writes the moved item at the end of group, inside the new groups named by quoted, laid out like the
    // neighbours and indented for its new depth.
    private Splice Insertion(byte[] source, ObjectNode group, List<string> quoted, byte[] memberBytes, string oldIndent)
    {
        var layout = NewMemberText.For(source, DocumentFormatting.Infer(source, defaults), group, group.Members.Count, trailingCommas: !strict);
        var newline = layout.Format.Newline;
        var text = layout.Wrap(quoted, indent => Reindent(JsonText.Text(memberBytes), oldIndent, indent, newline));
        return MemberWriter.Insert(source, group, group.Members.Count, layout.Format, text);
    }

    // The item's text with each later line moved from the old indent to the new one and every line break written as newline.
    private static string Reindent(string text, string oldIndent, string newIndent, string newline)
    {
        var builder = new StringBuilder(text.Length);
        var lineStart = true;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '\r' or '\n')
            {
                i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 1 : 0;
                builder.Append(newline);
                lineStart = true;
                continue;
            }

            if (lineStart && builder.Length > 0)
            {
                lineStart = false;
                if (string.CompareOrdinal(text, i, oldIndent, 0, oldIndent.Length) == 0)
                {
                    i += oldIndent.Length - 1;
                    builder.Append(newIndent);
                    continue;
                }
            }

            lineStart = false;
            builder.Append(c);
        }

        return builder.ToString();
    }

    // The splices that rewrite every reference in this layer naming the item or anything in it; null when one cannot be
    // written. Aliases inside values are read at the positions their token's type gives (ValueAliases), the type taken
    // from the merged layers where the token is in them, else from this layer alone.
    private List<Splice>? Rewrites(DocumentState current, Relocation relocation, ResolvedTokens before, int layer)
    {
        var types = new Dictionary<ObjectNode, string?>();
        foreach (var token in ResolvedOf(current).Tokens)
        {
            if (!token.IsInherited)
            {
                types[token.Node] = token.Type;
            }
        }

        foreach (var token in before.Tokens)
        {
            if (token.Layer == layer && !token.IsInherited)
            {
                types[token.Node] = token.Type;
            }
        }

        var splices = new List<Splice>();
        var sites = new List<ReferenceText>();
        var open = new Stack<ObjectNode>();
        open.Push(current.Root!);
        while (open.Count > 0)
        {
            var node = open.Pop();
            sites.Clear();
            if (node.Kind == NodeKind.Group)
            {
                if (node.ExtendsMember is { ValueKind: RawValueKind.String, Text: { } extends } member)
                {
                    sites.Add(new ReferenceText(member.ValueSpan, extends, AliasSyntax.Parse(extends, out _, out _) == CurlyReferenceKind.NotAReference));
                }

                foreach (var child in node.Members)
                {
                    if (child is { Role: MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken, SupersededBy: null, Node: { HasUnaddressableName: false } next })
                    {
                        open.Push(next);
                    }
                }
            }
            else if (node.Kind == NodeKind.Reference)
            {
                if (node.RefMember is { Text: { } pointer } member)
                {
                    sites.Add(new ReferenceText(member.ValueSpan, pointer, isPointer: true));
                }
            }
            else if (node.ValueMember is { } value)
            {
                if (value is { ValueKind: RawValueKind.String, Text: { } text })
                {
                    sites.Add(new ReferenceText(value.ValueSpan, text, isPointer: false));
                }
                else
                {
                    ValueAliases.CollectSites(node, value, types.TryGetValue(node, out var type) ? type : null, sites);
                }
            }

            foreach (var site in sites)
            {
                if (relocation.Rewrite(site.Text, site.IsPointer) is { } rewritten)
                {
                    splices.Add(new Splice(site.Span, JsonText.Utf8(rewritten)));
                }
                else if (!site.IsPointer && AliasSyntax.Parse(site.Text, out var target, out _) == CurlyReferenceKind.Reference && Relocation.IsUnder(relocation.FromNames, target))
                {
                    return null;
                }
            }
        }

        return splices;
    }

    // In source order, an insertion before a replacement at the same offset.
    private static List<Splice> Sorted(List<Splice> splices)
    {
        splices.Sort((a, b) => a.Span.Start != b.Span.Start ? a.Span.Start.CompareTo(b.Span.Start) : a.Span.Length.CompareTo(b.Span.Length));
        return splices;
    }
}

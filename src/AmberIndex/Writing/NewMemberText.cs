using System;
using System.Collections.Generic;
using System.Text;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>
/// Writes the text of a new member: a token, an empty group, or either inside new groups, laid out like its neighbours
/// (F03.4). Groups follow the container they are added to: on one line in a single-line container or a compact document,
/// otherwise one member per line, one indent unit deeper per level. A token follows the nearest token beside it in that
/// container (on one line or expanded, its padding, separator, indent and trailing comma), else the groups' layout.
/// </summary>
internal sealed class NewMemberText
{
    private readonly InsertionFormat format;
    private readonly FormattingProfile profile;
    private readonly bool groupsInline;
    private readonly bool groupTrailingCommas;

    // The nearest sibling token's own layout, or null when the container holds no token to copy.
    private readonly bool tokenInline;
    private readonly string openPad;
    private readonly string closePad;
    private readonly string? tokenMemberIndent;
    private readonly string? tokenClosingIndent;
    private readonly string tokenSeparator;
    private readonly string tokenInlineGap;
    private readonly bool tokenTrailingCommas;

    private NewMemberText(byte[] source, DocumentFormatting formatting, ObjectNode container, int position, bool trailingCommas)
    {
        format = formatting.ForInsertion(container.Span.Start);
        format = trailingCommas ? format : format.WithoutTrailingCommas();
        profile = formatting.Profile;
        groupTrailingCommas = trailingCommas && profile.TrailingCommas;
        groupsInline = !format.MemberOnOwnLine;
        openPad = string.Empty;
        closePad = string.Empty;
        tokenSeparator = format.NameSeparator;
        tokenInlineGap = format.InlineGap;
        tokenTrailingCommas = groupTrailingCommas;
        tokenInline = groupsInline;
        if (NearestToken(container.Members, position) is not { } sibling)
        {
            return;
        }

        var own = formatting.ForInsertion(sibling.Span.Start);
        tokenInline = groupsInline || own.ContainerIsSingleLine;
        tokenSeparator = own.NameSeparator;
        tokenInlineGap = own.InlineGap;
        tokenTrailingCommas = trailingCommas && own.TrailingCommas;
        if (own.ContainerIsSingleLine)
        {
            (openPad, closePad) = Padding(source, sibling.Span);
        }
        else
        {
            tokenMemberIndent = own.MemberIndent;
            tokenClosingIndent = own.ClosingIndent;
        }
    }

    /// <summary>Gets how the container writes a new member.</summary>
    public InsertionFormat Format => format;

    /// <summary>
    /// Creates the layout for a new member of <paramref name="container"/> before <c>Members[position]</c>; with
    /// <paramref name="trailingCommas"/> false (under <c>Strict</c>, which reports them) no trailing comma is written.
    /// </summary>
    public static NewMemberText For(byte[] source, DocumentFormatting formatting, ObjectNode container, int position, bool trailingCommas) =>
        new(source, formatting, container, position, trailingCommas);

    /// <summary>
    /// Returns <c>"names[0]": {"names[1]": ... }</c>: each name but the last a new group holding the next, the last holding
    /// a token with <paramref name="tokenMembers"/> (quoted names and JSON values, in order), or an empty group when that is
    /// null. Every name is already a quoted JSON string; a value on several lines is a <see cref="JsonText.TryReadRawValue"/>
    /// layout, whose continuation lines are indented here past the line that holds its member.
    /// </summary>
    public string Member(IReadOnlyList<string> names, IReadOnlyList<(string Name, string Value)>? tokenMembers)
    {
        var last = names.Count - 1;
        var text = names[last] + format.NameSeparator + (tokenMembers is null ? "{}" : Token(last, tokenMembers));
        for (var level = last - 1; level >= 0; level--)
        {
            text = names[level] + format.NameSeparator + Group(level, text);
        }

        return text;
    }

    /// <summary>
    /// Returns <c>"names[0]": {"names[1]": ... }</c> around an existing member (a moved token or group): each name a new
    /// group holding the next, the last holding the text <paramref name="member"/> returns for the indent of the line it
    /// starts on (empty where groups are written on one line). With no names, the member itself.
    /// </summary>
    public string Wrap(IReadOnlyList<string> names, Func<string, string> member)
    {
        var text = member(groupsInline ? string.Empty : Indent(names.Count));
        for (var level = names.Count - 1; level >= 0; level--)
        {
            text = names[level] + format.NameSeparator + Group(level, text);
        }

        return text;
    }

    // A token at level (0: a member of the container), with one member per line or on one line.
    private string Token(int level, IReadOnlyList<(string Name, string Value)> members)
    {
        var builder = new StringBuilder("{");
        if (tokenInline)
        {
            builder.Append(openPad);
            var line = level == 0 ? format.MemberIndent : Indent(level);
            for (var i = 0; i < members.Count; i++)
            {
                builder.Append(i == 0 ? string.Empty : "," + tokenInlineGap).Append(members[i].Name).Append(tokenSeparator)
                    .Append(JsonText.Indented(members[i].Value, format.Newline, line));
            }

            return builder.Append(tokenTrailingCommas ? "," : string.Empty).Append(closePad).Append('}').ToString();
        }

        var inner = level == 0 && tokenMemberIndent is not null ? tokenMemberIndent : Indent(level + 1);
        var closing = level == 0 && tokenClosingIndent is not null ? tokenClosingIndent : Indent(level);
        for (var i = 0; i < members.Count; i++)
        {
            builder.Append(i == 0 ? string.Empty : ",").Append(format.Newline).Append(inner)
                .Append(members[i].Name).Append(tokenSeparator).Append(JsonText.Indented(members[i].Value, format.Newline, inner));
        }

        return builder.Append(tokenTrailingCommas ? "," : string.Empty).Append(format.Newline).Append(closing).Append('}').ToString();
    }

    // A new group at level holding one member, whose text is already laid out for the level below.
    private string Group(int level, string member) => groupsInline
        ? "{" + member + "}"
        : "{" + format.Newline + Indent(level + 1) + member + (groupTrailingCommas ? "," : string.Empty) + format.Newline + Indent(level) + "}";

    private string Indent(int level)
    {
        var builder = new StringBuilder(format.MemberIndent);
        for (var i = 0; i < level; i++)
        {
            builder.Append(profile.IndentUnit);
        }

        return builder.ToString();
    }

    // The last token object before position, else the first after it.
    private static ObjectNode? NearestToken(IReadOnlyList<Member> members, int position)
    {
        for (var i = position - 1; i >= 0; i--)
        {
            if (members[i] is { Role: MemberRole.ChildToken, Node: { } node })
            {
                return node;
            }
        }

        for (var i = position; i < members.Count; i++)
        {
            if (members[i] is { Role: MemberRole.ChildToken, Node: { } node })
            {
                return node;
            }
        }

        return null;
    }

    // The spaces or tabs just inside a single-line object's braces, as in { "$value": 1 }.
    private static (string Open, string Close) Padding(byte[] source, TextSpan span)
    {
        var open = span.Start + 1;
        while (source[open] is (byte)' ' or (byte)'\t')
        {
            open++;
        }

        var close = span.End - 1;
        while (source[close - 1] is (byte)' ' or (byte)'\t')
        {
            close--;
        }

        var openPad = source[open] == (byte)'"' ? Ascii(source, span.Start + 1, open) : string.Empty;
        var closePad = close > open ? Ascii(source, close, span.End - 1) : string.Empty;
        return (openPad, closePad);
    }

    private static string Ascii(byte[] source, int start, int end)
    {
        var chars = new char[end - start];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)source[start + i];
        }

        return new string(chars);
    }
}

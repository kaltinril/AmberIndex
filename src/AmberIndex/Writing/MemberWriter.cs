using System;
using System.Collections.Generic;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>
/// Adds and removes whole members of an object as splices over the document's source, touching only the member's own
/// text, the one comma that goes with it and, when the member has its line to itself, that line.
/// </summary>
/// <remarks>
/// The bytes between two members, or between a brace and a member, are a gap: whitespace, comments and the one comma
/// (spans from the tree never cover them). Every scan here stays inside one such gap, so the work is linear in the gap.
/// A comment is never split or moved, and only a comment inside a removed member's own text (from its name to its comma)
/// is removed with it.
/// </remarks>
internal static class MemberWriter
{
    /// <summary>
    /// Returns the splice that writes <paramref name="member"/> (its name, separator and value, as text whose line breaks
    /// are already <paramref name="format"/>'s) as a new member of <paramref name="container"/>, before
    /// <c>Members[position]</c>, or after the last member when <paramref name="position"/> is the member count.
    /// </summary>
    /// <remarks>
    /// The new member takes its line, indent and comma style from <paramref name="format"/>. On its own line it goes after
    /// the comment that ends the previous member's line, so a trailing comment stays with the member it describes; a comment
    /// on the lines above the next member stays above that member.
    /// </remarks>
    public static Splice Insert(byte[] source, ObjectNode container, int position, InsertionFormat format, string member)
    {
        var members = container.Members;
        var open = container.Span.Start;
        var close = container.Span.End - 1;
        var newline = format.Newline;
        if (members.Count == 0)
        {
            // Whitespace before the closing brace is replaced, so "{}" and "{\n}" open the same way; a comment inside stays.
            var from = close;
            while (from > open + 1 && IsWhitespace(source[from - 1]))
            {
                from--;
            }

            var comma = format.TrailingCommas ? "," : string.Empty;
            var text = format.MemberOnOwnLine
                ? newline + format.MemberIndent + member + comma + newline + format.ClosingIndent
                : member + comma;
            return new Splice(TextSpan.FromBounds(from, close), JsonText.Utf8(text));
        }

        var previous = position > 0 ? members[position - 1] : null;

        // A comma follows the new member when a member follows it, or when the container ends with a trailing comma and
        // the format keeps that style (Strict never does).
        var follows = position < members.Count || format.TrailingCommas ? "," : string.Empty;
        if (format.MemberOnOwnLine)
        {
            var line = newline + format.MemberIndent + member;
            if (previous is null)
            {
                var openingLineEnd = LineEnd(source, open + 1);
                if (IsBreak(source[openingLineEnd]) || openingLineEnd != open + 1)
                {
                    return Splice.Insert(openingLineEnd, JsonText.Utf8(line + ","));
                }

                // The first member shares the opening brace's line: both go on lines of their own.
                var first = open + 1;
                while (IsSpace(source[first]))
                {
                    first++;
                }

                return new Splice(TextSpan.FromBounds(open + 1, first), JsonText.Utf8(line + "," + newline + format.MemberIndent));
            }

            var comma = CommaAfter(source, previous.ValueSpan.End);
            if (comma >= 0)
            {
                return Splice.Insert(LineEnd(source, comma + 1), JsonText.Utf8(line + follows));
            }

            // The previous member is the last one and has no comma: it gets one, and the rest of its line stays with it.
            var end = previous.ValueSpan.End;
            var at = LineEnd(source, end);
            var kept = source.AsSpan(end, at - end);
            var added = JsonText.Utf8(line);
            var text = new byte[1 + kept.Length + added.Length];
            text[0] = (byte)',';
            kept.CopyTo(text.AsSpan(1));
            added.CopyTo(text, 1 + kept.Length);
            return new Splice(TextSpan.FromBounds(end, at), text);
        }

        if (previous is null)
        {
            return Splice.Insert(members[0].KeySpan.Start, JsonText.Utf8(member + "," + format.InlineGap));
        }

        var inlineComma = CommaAfter(source, previous.ValueSpan.End);
        return inlineComma >= 0
            ? Splice.Insert(inlineComma + 1, JsonText.Utf8(format.InlineGap + member + follows))
            : Splice.Insert(previous.ValueSpan.End, JsonText.Utf8("," + format.InlineGap + member));
    }

    /// <summary>
    /// Returns the splices, in source order, that remove <c>Members[index]</c> of <paramref name="container"/>: the member
    /// with its comma, or, for a last member with no trailing comma, the previous member's comma. A member alone on its
    /// line takes the line with it; an object left with nothing but whitespace inside becomes <c>{}</c>.
    /// </summary>
    public static IReadOnlyList<Splice> Remove(byte[] source, ObjectNode container, int index)
    {
        var members = container.Members;
        var member = members[index];
        var open = container.Span.Start;
        var close = container.Span.End - 1;
        var start = member.KeySpan.Start;
        var comma = CommaAfter(source, member.ValueSpan.End);
        var end = comma >= 0 ? comma + 1 : member.ValueSpan.End;

        if (members.Count == 1 && IsBlank(source, open + 1, start) && IsBlank(source, end, close))
        {
            return [Splice.Remove(open + 1, close)];
        }

        // A last member with no trailing comma takes the previous member's comma.
        var previousComma = comma < 0 && index > 0 ? CommaAfter(source, members[index - 1].ValueSpan.End) : -1;
        var startsLine = StartsLine(source, start);
        var lineEnd = AfterLineBreak(source, end);

        // A comment on the lines directly above a member that starts its line belongs to it, and goes with it (accepted by
        // default, 2026-11-30).
        var above = CommentStart(source, container, index);
        if (startsLine && lineEnd >= 0)
        {
            start = LineStart(source, above);
            end = lineEnd;
        }
        else if (previousComma >= 0 && IsBlank(source, previousComma + 1, start) && (!startsLine || SkipSpaces(source, end) == close))
        {
            // "a": 1, "b": 2} and "a": 1,\n  "b": 2} both become "a": 1}: the closing brace stays where the member ended.
            return [Splice.Remove(previousComma, end)];
        }
        else if (comma >= 0 || startsLine)
        {
            start = above;
            // "a": 1, "b": 2 loses "a": 1, and the gap before "b"; a comment after a member that starts its line keeps the
            // line's indent; a member whose line ends after its comma takes the spaces before it, so no line ends in one.
            while (end < close && IsSpace(source[end]))
            {
                end++;
            }

            while (!startsLine && lineEnd >= 0 && IsSpace(source[start - 1]))
            {
                start--;
            }
        }
        else
        {
            // "a": 1, /* c */ "b": 2 loses , and "b": 2, keeping the comment; the comma is the previous member's.
            while (IsSpace(source[start - 1]))
            {
                start--;
            }
        }

        return previousComma >= 0 ? [Splice.Remove(previousComma, previousComma + 1), Splice.Remove(start, end)] : [Splice.Remove(start, end)];
    }

    /// <summary>
    /// Returns the offset of the comma that follows a value ending at <paramref name="from"/>, across whitespace and
    /// comments, or -1 when the next token is not a comma.
    /// </summary>
    public static int CommaAfter(byte[] source, int from)
    {
        var i = from;
        while (i < source.Length)
        {
            var b = source[i];
            if (IsWhitespace(b))
            {
                i++;
            }
            else if (IsComment(source, i, out var commentEnd))
            {
                i = commentEnd;
            }
            else
            {
                return b == (byte)',' ? i : -1;
            }
        }

        return -1;
    }

    // Where a new line goes after the text at anchor: the line break that ends anchor's line, past spaces, tabs and comments
    // that start on that line (a block comment may end on a later one); anchor itself when other text follows.
    private static int LineEnd(byte[] source, int anchor)
    {
        var i = anchor;
        while (i < source.Length)
        {
            var b = source[i];
            if (IsSpace(b))
            {
                i++;
            }
            else if (IsBreak(b))
            {
                return i;
            }
            else if (IsComment(source, i, out var end))
            {
                if (source[i + 1] == (byte)'/')
                {
                    return end;
                }

                // A block comment that starts on the line belongs to it, even when it runs onto later lines.
                i = end;
            }
            else
            {
                return anchor;
            }
        }

        return anchor;
    }

    // A comment starting at i, and the offset after it: a line comment ends before its line break.
    private static bool IsComment(byte[] source, int i, out int end)
    {
        end = i;
        if (source[i] != (byte)'/' || i + 1 >= source.Length)
        {
            return false;
        }

        if (source[i + 1] == (byte)'/')
        {
            end = i + 2;
            while (end < source.Length && !IsBreak(source[end]))
            {
                end++;
            }

            return true;
        }

        if (source[i + 1] == (byte)'*')
        {
            end = i + 2;
            while (end + 1 < source.Length && !(source[end] == (byte)'*' && source[end + 1] == (byte)'/'))
            {
                end++;
            }

            end = Math.Min(end + 2, source.Length);
            return true;
        }

        return false;
    }

    private static int SkipSpaces(byte[] source, int offset)
    {
        while (offset < source.Length && IsSpace(source[offset]))
        {
            offset++;
        }

        return offset;
    }

    /// <summary>
    /// Returns where the comment on the lines directly above member <paramref name="index"/> of <paramref name="container"/>
    /// starts, the comment that belongs to the member: whole lines of <c>//</c> or <c>/* */</c> comments with no blank line
    /// between them and the member, below the previous member and the container's opening brace. Returns the member's own
    /// start when it has none, or when it does not start its line.
    /// </summary>
    public static int CommentStart(byte[] source, ObjectNode container, int index)
    {
        var member = container.Members[index];
        var start = member.KeySpan.Start;
        if (!StartsLine(source, start))
        {
            return start;
        }

        var floor = index > 0 ? container.Members[index - 1].ValueSpan.End : container.Span.Start + 1;
        var lineStart = LineStart(source, start);
        while (lineStart > floor)
        {
            // The line above: back over its line break, then to its start.
            var contentEnd = lineStart;
            if (source[contentEnd - 1] == (byte)'\n')
            {
                contentEnd--;
            }

            if (contentEnd > floor && source[contentEnd - 1] == (byte)'\r')
            {
                contentEnd--;
            }

            var above = LineStart(source, contentEnd);
            if (above < floor)
            {
                break;
            }

            var first = above;
            while (first < contentEnd && IsSpace(source[first]))
            {
                first++;
            }

            var last = contentEnd;
            while (last > first && IsSpace(source[last - 1]))
            {
                last--;
            }

            // The end of a block comment: the whole block, which must start its own line. Checked first, since the block's
            // last line may itself start with "//" (BlockStart finds no block when the "*/" is inside a line comment).
            if (last - first >= 2 && source[last - 2] == (byte)'*' && source[last - 1] == (byte)'/'
                && BlockStart(source, floor, last - 2) is { } open)
            {
                if (!StartsLine(source, open))
                {
                    break;
                }

                start = open;
                lineStart = LineStart(source, open);
                continue;
            }

            // A line that starts inside a block comment (its "*/" mid-line, a line comment after it) belongs to that block:
            // the whole block, which must start its own line, never the line alone.
            if (OpenBlockAt(source, floor, above) is { } inside)
            {
                if (!StartsLine(source, inside))
                {
                    break;
                }

                start = inside;
                lineStart = LineStart(source, inside);
                continue;
            }

            if (last - first >= 2 && source[first] == (byte)'/' && source[first + 1] == (byte)'/')
            {
                start = first;
                lineStart = above;
                continue;
            }

            break;
        }

        return start;
    }

    // Where the block comment whose "*/" is at end begins, scanning forward from floor: a "/*" inside a block or line
    // comment opens nothing, so the last "/*" before end need not be the one that opens the block.
    private static int? BlockStart(byte[] source, int floor, int end)
    {
        var i = floor;
        while (i < end)
        {
            if (source[i] == (byte)'/' && source[i + 1] == (byte)'*')
            {
                var close = i + 2;
                while (close < end && !(source[close] == (byte)'*' && source[close + 1] == (byte)'/'))
                {
                    close++;
                }

                if (close == end)
                {
                    return i;
                }

                i = close + 2;
            }
            else if (source[i] == (byte)'/' && source[i + 1] == (byte)'/')
            {
                while (i < end && !IsBreak(source[i]))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }
        }

        return null;
    }

    // Where the block comment open at position begins, scanning forward from floor as BlockStart does; null when position
    // is outside every comment.
    private static int? OpenBlockAt(byte[] source, int floor, int position)
    {
        var i = floor;
        while (i < position - 1)
        {
            if (source[i] == (byte)'/' && source[i + 1] == (byte)'*')
            {
                var close = i + 2;
                while (close < position - 1 && !(source[close] == (byte)'*' && source[close + 1] == (byte)'/'))
                {
                    close++;
                }

                if (close >= position - 1)
                {
                    return i;
                }

                i = close + 2;
            }
            else if (source[i] == (byte)'/' && source[i + 1] == (byte)'/')
            {
                while (i < position && !IsBreak(source[i]))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }
        }

        return null;
    }

    /// <summary>Returns the spaces and tabs that start the line holding <paramref name="offset"/>.</summary>
    public static string LineIndent(byte[] source, int offset)
    {
        var start = LineStart(source, offset);
        var end = start;
        while (end < source.Length && IsSpace(source[end]))
        {
            end++;
        }

        var chars = new char[end - start];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)source[start + i];
        }

        return new string(chars);
    }

    private static int LineStart(byte[] source, int offset)
    {
        while (offset > 0 && !IsBreak(source[offset - 1]))
        {
            offset--;
        }

        return offset;
    }

    private static bool StartsLine(byte[] source, int offset)
    {
        for (var i = LineStart(source, offset); i < offset; i++)
        {
            if (!IsSpace(source[i]))
            {
                return false;
            }
        }

        return true;
    }

    // The offset after the line break that ends offset's line when only spaces and tabs come before it; -1 otherwise.
    private static int AfterLineBreak(byte[] source, int offset)
    {
        var i = offset;
        while (i < source.Length && IsSpace(source[i]))
        {
            i++;
        }

        if (i == source.Length || !IsBreak(source[i]))
        {
            return -1;
        }

        return source[i] == (byte)'\r' && i + 1 < source.Length && source[i + 1] == (byte)'\n' ? i + 2 : i + 1;
    }

    private static bool IsBlank(byte[] source, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (!IsWhitespace(source[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSpace(byte b) => b is (byte)' ' or (byte)'\t';

    private static bool IsBreak(byte b) => b is (byte)'\n' or (byte)'\r';

    private static bool IsWhitespace(byte b) => IsSpace(b) || IsBreak(b);
}

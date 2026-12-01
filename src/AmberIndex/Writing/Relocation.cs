using System;
using System.Text;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>
/// One rename or move of a token or group (F03.7): the old and new paths, and the rewrite of a reference that names the
/// item or anything inside it.
/// </summary>
/// <remarks>
/// A name holds no period (spec 5.1.1), so a path is inside the item exactly when its names start with the item's names.
/// Paths are compared name by name and a rewritten reference keeps everything after the item's names as written (a
/// pointer's escapes and the members after <c>$value</c>), so the work is linear in the reference.
/// </remarks>
internal sealed class Relocation
{
    public Relocation(TokenPath from, TokenPath to, bool isMove)
    {
        From = from;
        To = to;
        IsMove = isMove;
        FromNames = from.Text.Split('.');
        ToNames = to.Text.Split('.');
    }

    public TokenPath From { get; }

    public TokenPath To { get; }

    public bool IsMove { get; }

    public string[] FromNames { get; }

    public string[] ToNames { get; }

    /// <summary>Gets the item's name at its new place.</summary>
    public string NewName => ToNames[ToNames.Length - 1];

    /// <summary>Whether an alias's path is the item's path or runs through it.</summary>
    public static bool IsUnder(string[] names, TokenPath alias)
    {
        var i = 0;
        foreach (var segment in alias.Segments)
        {
            if (i == names.Length)
            {
                return true;
            }

            if (!segment.SequenceEqual(names[i].AsSpan()))
            {
                return false;
            }

            i++;
        }

        return i == names.Length;
    }

    /// <summary>Whether a same-document pointer's reference tokens start with the item's names.</summary>
    public static bool IsUnder(string[] names, string pointer)
    {
        if (!JsonPointer.TryParse(pointer, out var segments, out _) || segments.Length < names.Length)
        {
            return false;
        }

        for (var i = 0; i < names.Length; i++)
        {
            if (!string.Equals(segments[i], names[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns the rewritten JSON string of a reference that names the item or anything inside it, as an alias or a
    /// pointer to the new path; null when the reference names something else.
    /// </summary>
    public string? Rewrite(string text, bool isPointer)
    {
        if (isPointer)
        {
            if (!IsUnder(FromNames, text))
            {
                return null;
            }

            // The reference tokens after the item's names are kept as written, escapes included.
            var parts = text.Substring(2).Split('/');
            var pointer = new StringBuilder("#");
            foreach (var name in ToNames)
            {
                pointer.Append('/');
                Escape(pointer, name);
            }

            for (var i = FromNames.Length; i < parts.Length; i++)
            {
                pointer.Append('/').Append(parts[i]);
            }

            return JsonText.QuoteOrNull(pointer.ToString());
        }

        if (AliasSyntax.Parse(text, out var target, out _) != CurlyReferenceKind.Reference || !IsUnder(FromNames, target))
        {
            return null;
        }

        return JsonText.QuoteOrNull("{" + To.Text + target.Text.Substring(From.Text.Length) + "}");
    }

    // RFC 6901: ~ is written ~0 and / is written ~1.
    private static void Escape(StringBuilder pointer, string name)
    {
        foreach (var c in name)
        {
            _ = c switch
            {
                '~' => pointer.Append("~0"),
                '/' => pointer.Append("~1"),
                _ => pointer.Append(c),
            };
        }
    }
}

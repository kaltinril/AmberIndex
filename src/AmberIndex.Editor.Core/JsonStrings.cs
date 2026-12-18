using System;

namespace AmberIndex.Editor.Core;

/// <summary>Finds what changed between two spellings of a JSON value, widened to whole JSON strings.</summary>
internal static class JsonStrings
{
    /// <summary>
    /// Returns the part of each text between their common start and common end, widened so a string cut by either is
    /// whole: <c>{ "color": "{a.b}", "width": 1 }</c> and <c>{ "color": "{a.c}", "width": 1 }</c> give <c>"{a.b}"</c>
    /// and <c>"{a.c}"</c>.
    /// </summary>
    public static (string Old, string New) ChangedParts(string oldText, string newText)
    {
        var prefix = oldText.AsSpan().CommonPrefixLength(newText);
        var most = Math.Min(oldText.Length, newText.Length) - prefix;
        var suffix = 0;
        while (suffix < most && oldText[oldText.Length - 1 - suffix] == newText[newText.Length - 1 - suffix])
        {
            suffix++;
        }

        var start = StringStart(oldText, prefix);
        return (oldText[start..StringEnd(oldText, oldText.Length - suffix)], newText[start..StringEnd(newText, newText.Length - suffix)]);
    }

    // The opening quote of the string that holds the character at index, or index when none does.
    private static int StringStart(string text, int index)
    {
        var (inString, opened) = Scan(text, index);
        return inString ? opened : index;
    }

    // Past the closing quote of the string that holds the character before end, or end when none does.
    private static int StringEnd(string text, int end)
    {
        if (!Scan(text, end).InString)
        {
            return end;
        }

        for (var i = end; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == '"')
            {
                return i + 1;
            }
        }

        return text.Length;
    }

    // Whether the text before index ends inside a string, and where that string's opening quote is.
    private static (bool InString, int Opened) Scan(string text, int index)
    {
        var inString = false;
        var opened = 0;
        for (var i = 0; i < index; i++)
        {
            if (inString && text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == '"')
            {
                inString = !inString;
                opened = i;
            }
        }

        return (inString, opened);
    }
}

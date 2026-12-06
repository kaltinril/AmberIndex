using System;

namespace AmberIndex.Editor.Core;

/// <summary>Ranks how well a token or group matches a search query, for the tree filter and the alias picker.</summary>
internal static class FuzzyMatch
{
    private const int MaxFuzzy = 399;

    /// <summary>
    /// Returns a score, higher for a better match, or null for none: the name equal to the query, then the name or path
    /// starting with it, holding it, the description holding it, then (with <paramref name="fuzzy"/>) the query's
    /// characters in order anywhere in the path. Every comparison ignores case.
    /// </summary>
    public static int? Rank(string name, string path, string? description, string query, bool fuzzy)
    {
        const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
        if (name.Equals(query, IgnoreCase))
        {
            return 1000;
        }

        if (name.StartsWith(query, IgnoreCase))
        {
            return 900;
        }

        if (path.StartsWith(query, IgnoreCase))
        {
            return 850;
        }

        if (name.Contains(query, IgnoreCase))
        {
            return 800;
        }

        if (path.Contains(query, IgnoreCase))
        {
            return 700;
        }

        if (description is not null && description.Contains(query, IgnoreCase))
        {
            return 500;
        }

        return fuzzy && Subsequence(path, query) is { } score ? 100 + Math.Min(score, MaxFuzzy) : null;
    }

    // Each query character is taken at its first place after the previous one; a character that starts a segment or a word
    // or follows the previous match scores more, so "spd" ranks Enemy.Speed above Enemy.Boss.Spread.
    private static int? Subsequence(string text, string query)
    {
        var score = 0;
        var at = -1;
        foreach (var wanted in query)
        {
            if (char.IsWhiteSpace(wanted))
            {
                continue;
            }

            var found = -1;
            for (var i = at + 1; i < text.Length; i++)
            {
                if (char.ToUpperInvariant(text[i]) == char.ToUpperInvariant(wanted))
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
            {
                return null;
            }

            score += 1;
            if (found == 0 || text[found - 1] is '.' or ' ' or '-' or '_' || (char.IsUpper(text[found]) && char.IsLower(text[found - 1])))
            {
                score += 8;
            }

            if (found == at + 1)
            {
                score += 5;
            }

            score -= Math.Min(found - at - 1, 3);
            at = found;
        }

        return Math.Max(score, 1);
    }
}

namespace AmberIndex.Editor.Shell;

using System;
using System.Buffers;

/// <summary>
/// The palette's fuzzy match: the query's letters must appear in the text in order, ignoring case; a match scores more
/// for letters at word starts (the text's start, after a space or punctuation such as <c>.-_/:</c>, or a capital after a
/// lower-case letter), for runs of adjacent letters and for a first letter at a word start, and less for gaps. The best
/// scoring alignment is found, not the first.
/// </summary>
public static class FuzzyMatcher
{
    private const int MatchScore = 16;
    private const int BoundaryBonus = 10;
    private const int CamelBonus = 8;
    private const int FirstLetterMultiplier = 2;
    private const int ConsecutiveBonus = 8;
    private const int GapStart = -3;
    private const int GapExtension = -1;
    private const int None = int.MinValue / 2;

    /// <summary>Gets the match's score, or <see langword="null"/> when the text does not contain the query's letters in order.</summary>
    public static int? Score(string query, string text) => Run(query, text, positions: null);

    /// <summary>Gets the match's score and the positions in the text it matched, or <see langword="null"/> and none.</summary>
    public static int? Match(string query, string text, out int[] positions)
    {
        ArgumentNullException.ThrowIfNull(query);
        positions = new int[query.Length];
        var score = Run(query, text, positions);
        if (score is null)
        {
            positions = [];
        }

        return score;
    }

    private static int? Run(string query, string text, int[]? positions)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(text);
        var m = query.Length;
        var n = text.Length;
        if (m == 0)
        {
            return 0;
        }

        if (m > n || !IsSubsequence(query, text))
        {
            return null;
        }

        // scores[i * n + j]: the best score of the first i + 1 query letters with letter i at text position j.
        // from[i * n + j]: the position letter i - 1 took on that best path.
        var scores = ArrayPool<int>.Shared.Rent(m * n);
        var from = ArrayPool<int>.Shared.Rent(m * n);
        try
        {
            for (var j = 0; j < n; j++)
            {
                scores[j] = Same(query[0], text[j]) ? MatchScore + (FirstLetterMultiplier * Bonus(text, j)) : None;
            }

            for (var i = 1; i < m; i++)
            {
                var row = i * n;
                var previous = row - n;
                var gap = None;
                var gapFrom = -1;
                for (var j = 0; j < n; j++)
                {
                    // The best earlier position at least two before j, with the gap's cost carried along.
                    if (j >= 2)
                    {
                        gap += GapExtension;
                        var opened = scores[previous + j - 2] + GapStart;
                        if (opened > gap)
                        {
                            gap = opened;
                            gapFrom = j - 2;
                        }
                    }

                    scores[row + j] = None;
                    if (j < i || !Same(query[i], text[j]))
                    {
                        continue;
                    }

                    var adjacent = scores[previous + j - 1];
                    var run = adjacent > None ? adjacent + ConsecutiveBonus : None;
                    var best = run >= gap ? run : gap;
                    if (best <= None)
                    {
                        continue;
                    }

                    scores[row + j] = MatchScore + Bonus(text, j) + best;
                    from[row + j] = run >= gap ? j - 1 : gapFrom;
                }
            }

            var last = (m - 1) * n;
            var end = -1;
            for (var j = 0; j < n; j++)
            {
                if (scores[last + j] > None && (end < 0 || scores[last + j] > scores[last + end]))
                {
                    end = j;
                }
            }

            if (end < 0)
            {
                return null;
            }

            if (positions is not null)
            {
                for (int i = m - 1, j = end; i >= 0; i--)
                {
                    positions[i] = j;
                    j = i > 0 ? from[(i * n) + j] : j;
                }
            }

            return scores[last + end];
        }
        finally
        {
            ArrayPool<int>.Shared.Return(scores);
            ArrayPool<int>.Shared.Return(from);
        }
    }

    private static bool IsSubsequence(string query, string text)
    {
        var i = 0;
        for (var j = 0; j < text.Length && i < query.Length; j++)
        {
            if (Same(query[i], text[j]))
            {
                i++;
            }
        }

        return i == query.Length;
    }

    private static bool Same(char a, char b) => a == b || char.ToLowerInvariant(a) == char.ToLowerInvariant(b);

    private static int Bonus(string text, int j)
    {
        var current = text[j];
        if (j == 0)
        {
            return BoundaryBonus;
        }

        var before = text[j - 1];
        if (!char.IsLetterOrDigit(before) && char.IsLetterOrDigit(current))
        {
            return BoundaryBonus;
        }

        return char.IsLower(before) && char.IsUpper(current) ? CamelBonus : 0;
    }
}

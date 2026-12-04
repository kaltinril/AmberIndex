using System;
using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <content>The alias picker's candidates (F19.6); the references themselves are on <see cref="TokenDetails"/>.</content>
public sealed partial class EditorViewModel
{
    /// <summary>
    /// Returns the tokens the selected token may alias with <see cref="SetAlias"/>: tokens of its type, or of any type when
    /// it has no <c>$type</c> of its own and no token names it (it then takes its target's type); never itself, a token
    /// whose value reaches it (which would close a cycle), a token in error or one with no type.
    /// </summary>
    /// <param name="query">
    /// Text to narrow the list by, matched against each name and path as <see cref="FilterText"/> matches, fuzzy matches
    /// included; null or blank for every candidate.
    /// </param>
    /// <returns>
    /// The candidates sorted by path, or with a query best match first; empty when no token is selected (nothing, or a
    /// group).
    /// </returns>
    public IReadOnlyList<TokenNodeViewModel> GetAliasCandidates(string? query = null)
    {
        if (selectedNode is not { IsGroup: false } node || Document is not { } document)
        {
            return [];
        }

        var index = references.Value;
        var blocked = index.ReachingTokens(node.Path);
        blocked.Add(node.Path);
        var anyType = index.UsedBy(node.Path, isGroup: false).Count == 0 && !HasOwnType(document, node.Path);
        var text = query?.Trim() ?? string.Empty;
        var candidates = new List<(TokenNodeViewModel Node, int Score)>();
        foreach (var candidate in orderedNodes)
        {
            if (candidate.IsGroup || candidate.IsInError || candidate.Type is null || blocked.Contains(candidate.Path)
                || (!anyType && candidate.Type != node.Type))
            {
                continue;
            }

            if (text.Length == 0)
            {
                candidates.Add((candidate, 0));
            }
            else if (FuzzyMatch.Rank(candidate.Name, candidate.Path, null, text, fuzzy: true) is { } score)
            {
                candidates.Add((candidate, score));
            }
        }

        candidates.Sort((a, b) =>
        {
            var byScore = b.Score.CompareTo(a.Score);
            if (byScore != 0)
            {
                return byScore;
            }

            var byPath = StringComparer.OrdinalIgnoreCase.Compare(a.Node.Path, b.Node.Path);
            return byPath != 0 ? byPath : StringComparer.Ordinal.Compare(a.Node.Path, b.Node.Path);
        });
        return candidates.ConvertAll(candidate => candidate.Node);
    }

    // A token inherited through $extends is not written here, so it counts as typed: its type stays the one it has.
    private static bool HasOwnType(TokenDocument document, string path)
    {
        using var written = WrittenJson.Parse(document);
        return written is null
            || !WrittenJson.TryFind(written.RootElement, path, out var token)
            || WrittenJson.OwnString(token, "$type") is not null;
    }
}

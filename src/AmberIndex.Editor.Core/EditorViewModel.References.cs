using System;
using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <content>The alias picker's candidates (F19.6); the references themselves are on <see cref="TokenDetails"/>.</content>
public sealed partial class EditorViewModel
{
    private System.Text.Json.JsonDocument? written;
    private TokenDocument? writtenDocument;
    private int writtenVersion = -1;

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
        if (selectedNode is not { IsGroup: false } node || Document is null)
        {
            return [];
        }

        var index = references.Value;
        var blocked = index.ReachingTokens(node.Path);
        blocked.Add(node.Path);
        var anyType = index.UsedBy(node.Path, isGroup: false).Count == 0 && !node.IsInherited && !HasOwnType(node.Path);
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

    /// <summary>
    /// Returns the value <see cref="TokenDetails.Value"/> would show for the token at a path, selected or not, such as a
    /// candidate's in the alias picker: a number as its shortest text, any other value as raw JSON, an alias resolved.
    /// </summary>
    /// <param name="path">The dot path.</param>
    /// <returns>The value; null for a group, a path with no token, or a token in error with no value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public string? GetShownValue(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return tokens.TryGetInfo(path, out var info) && info is { IsGroup: false } ? TokenDetails.ShownValue(tokens, info) : null;
    }

    // A token inherited through $extends is not written here, so it counts as typed: its type stays the one it has; so
    // does one whose written text cannot be read.
    private bool HasOwnType(string path) => !TryGetWritten(path, out var token) || WrittenJson.OwnString(token, "$type") is not null;

    // The $type the token or group at a path writes itself, or null.
    internal string? OwnTypeAt(string path) => TryGetWritten(path, out var item) ? WrittenJson.OwnString(item, "$type") : null;

    // The written object at a path, from one parse of the document's text per version: selecting, typing in the alias
    // picker and reading the own type never parse the file again until it changes.
    private bool TryGetWritten(string path, out System.Text.Json.JsonElement element)
    {
        element = default;
        if (Document is not { } document)
        {
            return false;
        }

        if (!ReferenceEquals(writtenDocument, document) || writtenVersion != document.Version)
        {
            written?.Dispose();
            written = WrittenJson.Parse(CurrentBytes(document));
            writtenDocument = document;
            writtenVersion = document.Version;
        }

        return written is not null && WrittenJson.TryFind(written.RootElement, path, out element);
    }
}

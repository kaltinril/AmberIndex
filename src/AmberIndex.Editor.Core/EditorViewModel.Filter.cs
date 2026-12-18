using System;
using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <content>
/// Search and filters over the tree (F19.3), and the tree commands: expand all, collapse all and reveal.
/// </content>
public sealed partial class EditorViewModel
{
    private string filterText = string.Empty;
    private string? filterType;
    private bool filterDeprecated;
    private bool filterHasErrors;
    private bool filterFuzzy = true;
    private HashSet<string>? expandedBeforeFilter;
    private HashSet<TokenNodeViewModel>? filterShown;
    private List<TokenNodeViewModel> filterMatches = [];
    private bool reportedFilterActive;
    private int reportedMatchCount;

    /// <summary>
    /// Gets or sets the search text: a node matches when its name or path holds it, its description holds it, or (with
    /// <see cref="FilterFuzzy"/>) its path holds its characters in order; case is ignored. Empty matches every node.
    /// </summary>
    /// <remarks>
    /// While any filter is set (<see cref="IsFilterActive"/>), <see cref="VisibleNodes"/> shows only the matches and the
    /// groups above them, which are expanded; clearing every filter restores the expansion from before.
    /// </remarks>
    public string FilterText
    {
        get => filterText;
        set => SetFilter(ref filterText, value ?? string.Empty, nameof(FilterText));
    }

    /// <summary>Gets or sets the type a token must have to match, such as <c>color</c>; null for any. Groups never match it.</summary>
    public string? FilterType
    {
        get => filterType;
        set => SetFilter(ref filterType, string.IsNullOrEmpty(value) ? null : value, nameof(FilterType));
    }

    /// <summary>Gets or sets whether only deprecated tokens and groups match.</summary>
    public bool FilterDeprecated
    {
        get => filterDeprecated;
        set => SetFilter(ref filterDeprecated, value, nameof(FilterDeprecated));
    }

    /// <summary>Gets or sets whether only tokens and groups in error (<see cref="TokenNodeViewModel.IsInError"/>) match.</summary>
    public bool FilterHasErrors
    {
        get => filterHasErrors;
        set => SetFilter(ref filterHasErrors, value, nameof(FilterHasErrors));
    }

    /// <summary>
    /// Gets or sets whether <see cref="FilterText"/> also matches a path holding its characters in order (<c>espd</c> finds
    /// <c>Enemy.Speed</c>), ranked below every substring match; on by default.
    /// </summary>
    public bool FilterFuzzy
    {
        get => filterFuzzy;
        set => SetFilter(ref filterFuzzy, value, nameof(FilterFuzzy));
    }

    /// <summary>Gets whether any filter is set: search text, a type, deprecated, in error or a defining layer.</summary>
    public bool IsFilterActive => filterText.Trim().Length > 0 || filterType is not null || filterDeprecated || filterHasErrors || filterLayer is not null;

    /// <summary>Gets how many tokens and groups match the filters; 0 when none is set.</summary>
    public int FilterMatchCount => filterMatches.Count;

    /// <summary>
    /// Gets the tokens and groups that match the filters, best first: by how well they match the search text, then in
    /// document order; empty when no filter is set. For a results list or jumping to the first match.
    /// </summary>
    public IReadOnlyList<TokenNodeViewModel> FilterMatches => filterMatches;

    /// <summary>Clears the search text and every filter, restoring the expansion from before the filtering, with the selection shown.</summary>
    public void ClearFilter()
    {
        var changed = new List<string>();
        if (filterText.Length > 0)
        {
            filterText = string.Empty;
            changed.Add(nameof(FilterText));
        }

        if (filterType is not null)
        {
            filterType = null;
            changed.Add(nameof(FilterType));
        }

        if (filterDeprecated)
        {
            filterDeprecated = false;
            changed.Add(nameof(FilterDeprecated));
        }

        if (filterHasErrors)
        {
            filterHasErrors = false;
            changed.Add(nameof(FilterHasErrors));
        }

        if (filterLayer is not null)
        {
            filterLayer = null;
            changed.Add(nameof(FilterLayer));
        }

        foreach (var name in changed)
        {
            OnPropertyChanged(name);
        }

        OnFilterChanged();
    }

    /// <summary>Returns the types the open file's tokens have, sorted, for a type filter's choices.</summary>
    /// <returns>The distinct types; empty when no file is open.</returns>
    public IReadOnlyList<string> GetTypesInUse()
    {
        var types = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var node in orderedNodes)
        {
            if (!node.IsGroup && node.Type is { } type)
            {
                types.Add(type);
            }
        }

        return [.. types];
    }

    /// <summary>Expands every group, raising <see cref="VisibleNodes"/>'s change once.</summary>
    public void ExpandAll() => SetAllExpanded(true);

    /// <summary>Collapses every group, so the tree shows only the top level, raising <see cref="VisibleNodes"/>'s change once.</summary>
    public void CollapseAll() => SetAllExpanded(false);

    /// <summary>
    /// Shows and selects the token or group at a path: expands the groups above it and, when the filters hide it, clears
    /// them (<see cref="ClearFilter"/>).
    /// </summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <returns><see langword="false"/> when the open file has no token or group at the path; nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool Reveal(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!nodes.TryGetValue(path, out var node))
        {
            return false;
        }

        if (filterShown is not null && !filterShown.Contains(node))
        {
            ClearFilter();
        }

        Select(node);
        return true;
    }

    private void SetAllExpanded(bool expanded)
    {
        deferVisibleNodes = true;
        try
        {
            foreach (var node in orderedNodes)
            {
                if (node.IsGroup)
                {
                    node.IsExpanded = expanded;
                }
            }
        }
        finally
        {
            deferVisibleNodes = false;
        }

        RefreshVisibleNodes();
    }

    private void SetFilter<T>(ref T field, T value, string propertyName)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
        OnFilterChanged();
    }

    private void OnFilterChanged()
    {
        if (!ApplyFilter() && expandedBeforeFilter is { } expanded)
        {
            // The last filter was cleared: back to the expansion from before, with the selection still shown.
            expandedBeforeFilter = null;
            deferVisibleNodes = true;
            try
            {
                foreach (var node in orderedNodes)
                {
                    node.IsFilterMatch = false;
                    if (node.IsGroup)
                    {
                        node.IsExpanded = expanded.Contains(node.Path);
                    }
                }

                for (var group = selectedNode?.Parent; group is not null; group = group.Parent)
                {
                    group.IsExpanded = true;
                }
            }
            finally
            {
                deferVisibleNodes = false;
            }
        }

        RefreshVisibleNodes();
        RaiseFilterResults();
    }

    // Marks the matches and expands the groups above them; returns whether a filter is set. The caller lists the visible
    // nodes again.
    private bool ApplyFilter()
    {
        if (!IsFilterActive)
        {
            filterShown = null;
            filterMatches = [];
            return false;
        }

        expandedBeforeFilter ??= ExpandedPaths();
        var query = filterText.Trim();
        var layerIndex = filterLayer is null ? -1 : layers.IndexOf(filterLayer);
        var scored = new List<(TokenNodeViewModel Node, int Score, int Order)>();
        var shown = new HashSet<TokenNodeViewModel>();
        deferVisibleNodes = true;
        try
        {
            for (var i = 0; i < orderedNodes.Count; i++)
            {
                var node = orderedNodes[i];
                var score = Match(node, query, layerIndex);
                node.IsFilterMatch = score is not null;
                if (score is null)
                {
                    continue;
                }

                scored.Add((node, score.Value, i));
                shown.Add(node);
                for (var group = node.Parent; group is not null; group = group.Parent)
                {
                    shown.Add(group);
                    group.IsExpanded = true;
                }
            }
        }
        finally
        {
            deferVisibleNodes = false;
            visibleNodesStale = false;
        }

        scored.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Order.CompareTo(b.Order));
        filterMatches = scored.ConvertAll(match => match.Node);
        filterShown = shown;
        return true;
    }

    private int? Match(TokenNodeViewModel node, string query, int layerIndex)
    {
        if ((filterType is not null && (node.IsGroup || node.Type != filterType))
            || (filterLayer is not null && (node.IsGroup || node.LayerIndex != layerIndex))
            || (filterDeprecated && !node.IsDeprecated)
            || (filterHasErrors && !node.IsInError))
        {
            return null;
        }

        return query.Length == 0 ? 0 : FuzzyMatch.Rank(node.Name, node.Path, node.Description, query, filterFuzzy);
    }

    private void RaiseFilterResults()
    {
        if (reportedFilterActive != IsFilterActive)
        {
            reportedFilterActive = IsFilterActive;
            OnPropertyChanged(nameof(IsFilterActive));
        }

        if (reportedMatchCount != FilterMatchCount)
        {
            reportedMatchCount = FilterMatchCount;
            OnPropertyChanged(nameof(FilterMatchCount));
        }

        OnPropertyChanged(nameof(FilterMatches));
    }

    // A file opened, started or closed shows from the top with no filter.
    private void ResetFilter()
    {
        expandedBeforeFilter = null;
        if (IsFilterActive)
        {
            ClearFilter();
        }
    }
}

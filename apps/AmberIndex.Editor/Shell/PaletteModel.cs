namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia.Media;

/// <summary>
/// The palette's search, without the view: the items, the query, the ranked results and the selection. Rows that can be
/// chosen come first; within them, and within the rest, the best fuzzy match (<see cref="FuzzyMatcher"/>) of the title
/// comes first (a match across the detail and the title counts a little less), then the shorter title, then the items'
/// own order. With no query the items keep their order.
/// </summary>
public sealed class PaletteModel : INotifyPropertyChanged
{
    // A match that needs the detail (the category) ranks below the same quality of match in the title alone.
    private const int DetailPenalty = 12;

    private readonly Func<string, Geometry?>? icons;
    private string query = string.Empty;
    private IReadOnlyList<PaletteEntry> results = [];
    private int selectedIndex = -1;

    /// <summary>Creates the search over the items.</summary>
    /// <param name="items">The rows, in their own order.</param>
    /// <param name="icons">Finds an icon geometry by its key; <see langword="null"/> for rows without icons.</param>
    public PaletteModel(IReadOnlyList<PaletteItem> items, Func<string, Geometry?>? icons = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = items;
        this.icons = icons;
        Rank();
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the items, in their own order.</summary>
    public IReadOnlyList<PaletteItem> Items { get; }

    /// <summary>Gets or sets the search text; setting it ranks the results again and selects the first.</summary>
    public string Query
    {
        get => query;
        set
        {
            value ??= string.Empty;
            if (value == query)
            {
                return;
            }

            query = value;
            Changed(nameof(Query));
            Rank();
        }
    }

    /// <summary>Gets the matching rows, best first.</summary>
    public IReadOnlyList<PaletteEntry> Results => results;

    /// <summary>Gets whether no row matches.</summary>
    public bool HasNoResults => results.Count == 0;

    /// <summary>Gets or sets the selected row's index, or -1 when there are no rows.</summary>
    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            var clamped = results.Count == 0 ? -1 : Math.Clamp(value, 0, results.Count - 1);
            if (clamped == selectedIndex)
            {
                return;
            }

            selectedIndex = clamped;
            Changed(nameof(SelectedIndex));
            Changed(nameof(Selected));
        }
    }

    /// <summary>Gets the selected row, or <see langword="null"/>.</summary>
    public PaletteEntry? Selected => selectedIndex >= 0 ? results[selectedIndex] : null;

    /// <summary>Moves the selection by some rows, wrapping around at either end.</summary>
    public void MoveSelection(int delta)
    {
        if (results.Count == 0)
        {
            return;
        }

        var count = results.Count;
        SelectedIndex = (((selectedIndex + delta) % count) + count) % count;
    }

    /// <summary>Moves the selection by a page without wrapping (Page Up, Page Down).</summary>
    public void MovePage(int delta) => SelectedIndex = Math.Max(0, selectedIndex + delta);

    /// <summary>Gets the selected item if it can be chosen, or <see langword="null"/>.</summary>
    public PaletteItem? Choose() => Selected is { IsEnabled: true } selected ? selected.Item : null;

    private void Rank()
    {
        var ranked = new List<(PaletteItem Item, int Score, bool Detail, int Index)>(Items.Count);
        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            if (query.Length == 0)
            {
                ranked.Add((item, 0, false, i));
            }
            else if (FuzzyMatcher.Score(query, item.Title) is { } score)
            {
                ranked.Add((item, score, false, i));
            }
            else if (item.Detail.Length > 0 && FuzzyMatcher.Score(query, item.Detail + " " + item.Title) is { } combined)
            {
                ranked.Add((item, combined - DetailPenalty, true, i));
            }
        }

        var searching = query.Length > 0;
        ranked.Sort((a, b) =>
        {
            var order = b.Item.IsEnabled.CompareTo(a.Item.IsEnabled);
            if (order == 0 && searching)
            {
                order = b.Score.CompareTo(a.Score);
            }

            if (order == 0 && searching)
            {
                order = a.Item.Title.Length.CompareTo(b.Item.Title.Length);
            }

            return order != 0 ? order : a.Index.CompareTo(b.Index);
        });

        var entries = new PaletteEntry[ranked.Count];
        for (var i = 0; i < entries.Length; i++)
        {
            var item = ranked[i].Item;
            entries[i] = new PaletteEntry(item, query, ranked[i].Detail, item.IconKey is { } key ? icons?.Invoke(key) : null);
        }

        results = entries;
        selectedIndex = -1;
        Changed(nameof(Results));
        Changed(nameof(HasNoResults));
        SelectedIndex = 0;
        if (results.Count == 0)
        {
            Changed(nameof(SelectedIndex));
            Changed(nameof(Selected));
        }
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

namespace AmberIndex.Editor.Shell;

using System.Collections.Generic;
using Avalonia.Media;

/// <summary>A row of the palette's results: an item and the letters of its title the query matched.</summary>
public sealed class PaletteEntry
{
    private readonly string query;
    private readonly bool matchedDetail;
    private IReadOnlyList<int>? highlights;

    internal PaletteEntry(PaletteItem item, string query, bool matchedDetail, Geometry? icon)
    {
        Item = item;
        this.query = query;
        this.matchedDetail = matchedDetail;
        Icon = icon;
    }

    /// <summary>Gets the item.</summary>
    public PaletteItem Item { get; }

    /// <summary>Gets the title.</summary>
    public string Title => Item.Title;

    /// <summary>Gets the detail shown beside the title.</summary>
    public string Detail => Item.Detail;

    /// <summary>Gets whether the row has a detail to show.</summary>
    public bool HasDetail => Item.Detail.Length > 0;

    /// <summary>Gets the row's icon, or <see langword="null"/>.</summary>
    public Geometry? Icon { get; }

    /// <summary>Gets whether the row can be chosen.</summary>
    public bool IsEnabled => Item.IsEnabled;

    /// <summary>Gets whether the title is shown in the monospace face.</summary>
    public bool IsCode => Item.IsCode;

    /// <summary>Gets the shortcut's keys.</summary>
    public IReadOnlyList<string> GestureParts => Item.GestureParts;

    /// <summary>Gets the positions in the title the query matched; worked out only for rows that are shown.</summary>
    public IReadOnlyList<int> Highlights => highlights ??= FindHighlights();

    private int[] FindHighlights()
    {
        if (query.Length == 0)
        {
            return [];
        }

        if (!matchedDetail)
        {
            FuzzyMatcher.Match(query, Title, out var positions);
            return positions;
        }

        // Matched across "detail title": only the letters in the title are highlighted.
        var offset = Detail.Length + 1;
        FuzzyMatcher.Match(query, Detail + " " + Title, out var combined);
        var inTitle = new List<int>(combined.Length);
        foreach (var position in combined)
        {
            if (position >= offset)
            {
                inTitle.Add(position - offset);
            }
        }

        return [.. inTitle];
    }
}

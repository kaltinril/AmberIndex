namespace AmberIndex.Editor;

using System.Collections.Generic;
using System.Globalization;

/// <content>The search box's filter chips: the type dropdown and the match count.</content>
public sealed partial class MainViewModel
{
    /// <summary>The type filter's choice for every type.</summary>
    public const string AllTypes = "All types";

    private IReadOnlyList<string> filterTypes = [AllTypes];

    /// <summary>Gets the type filter's choices: every type, then each type the open file's tokens have.</summary>
    public IReadOnlyList<string> FilterTypes => filterTypes;

    /// <summary>Gets or sets the type filter's choice; <see cref="AllTypes"/> clears it.</summary>
    public string SelectedFilterType
    {
        get => Editor.FilterType ?? AllTypes;
        set => Editor.FilterType = value is null or AllTypes ? null : value;
    }

    /// <summary>Gets how many tokens and groups match while a filter is set, in words; empty otherwise.</summary>
    public string MatchCountText => !Editor.IsFilterActive ? string.Empty
        : Editor.FilterMatchCount == 0 ? "No matches"
        : Editor.FilterMatchCount == 1 ? "1 match"
        : Editor.FilterMatchCount.ToString(CultureInfo.CurrentCulture) + " matches";

    private void RefreshFilterTypes()
    {
        var types = new List<string> { AllTypes };
        types.AddRange(Editor.GetTypesInUse());
        if (types.Count == filterTypes.Count && types.TrueForAll(type => ((IList<string>)filterTypes).Contains(type)))
        {
            return;
        }

        filterTypes = types;
        OnPropertyChanged(nameof(FilterTypes));
        OnPropertyChanged(nameof(SelectedFilterType));
    }
}

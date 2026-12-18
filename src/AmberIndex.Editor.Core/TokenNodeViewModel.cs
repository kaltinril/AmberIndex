using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace AmberIndex.Editor.Core;

/// <summary>One token or group in the editor's tree.</summary>
/// <remarks>
/// Taken from one listing of the open file: an edit or a new file replaces every node, so a node never changes except
/// for <see cref="IsExpanded"/>. It copies what the tree shows instead of keeping the listing's <see cref="TokenInfo"/>,
/// which would keep that whole state of the token set alive.
/// </remarks>
public sealed class TokenNodeViewModel : INotifyPropertyChanged
{
    private readonly List<TokenNodeViewModel> children = [];
    private readonly Action<TokenNodeViewModel> expandedChanged;
    private bool isExpanded;
    private bool isFilterMatch;

    internal TokenNodeViewModel(TokenInfo info, TokenColor? color, TokenNodeViewModel? parent, bool isExpanded, Action<TokenNodeViewModel> expandedChanged)
    {
        Color = color;
        Path = info.Path;
        Name = parent is null ? Path : Path[(parent.Path.Length + 1)..];
        Depth = parent is null ? 0 : parent.Depth + 1;
        Parent = parent;
        IsGroup = info.IsGroup;
        Type = info.Type;
        IsDeprecated = info.IsDeprecated;
        IsInherited = info.IsInherited;
        IsInError = info.IsInError;
        Description = info.Description;
        LayerIndex = info.LayerIndex;
        this.isExpanded = isExpanded;
        this.expandedChanged = expandedChanged;
        parent?.children.Add(this);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the dot path, such as <c>Enemy.Speed</c>.</summary>
    public string Path { get; }

    /// <summary>Gets a <c>color</c> token's resolved color, for a swatch; null for any other node.</summary>
    public TokenColor? Color { get; }

    /// <summary>Gets the last segment of the path, the name the tree shows.</summary>
    public string Name { get; }

    /// <summary>Gets how deep the node is: 0 for a top-level token or group.</summary>
    public int Depth { get; }

    /// <summary>Gets whether this node is a group rather than a token.</summary>
    public bool IsGroup { get; }

    /// <summary>Gets the token's determined type or the group's own (<see cref="TokenInfo.Type"/>), or null when there is none.</summary>
    public string? Type { get; }

    /// <summary>Gets whether the token or group is deprecated, by its own <c>$deprecated</c> or a group's above it.</summary>
    public bool IsDeprecated { get; }

    /// <summary>Gets whether it exists only by inheritance through <c>$extends</c>.</summary>
    public bool IsInherited { get; }

    /// <summary>Gets whether an error (not a warning) of the open file names this token or group.</summary>
    public bool IsInError { get; }

    /// <summary>Gets the <c>$description</c>, or null when there is none.</summary>
    public string? Description { get; }

    /// <summary>
    /// Gets the index in <see cref="EditorViewModel.Layers"/> of the layer that defines it (<see cref="TokenInfo.LayerIndex"/>):
    /// for a group, the last one that writes it. The whole tree is replaced when the layers change.
    /// </summary>
    public int LayerIndex { get; }

    /// <summary>Gets how many tokens the group holds, at any depth, for a label such as <c>Enemy (12)</c>; 0 for a token.</summary>
    public int TokenCount { get; internal set; }

    /// <summary>
    /// Gets whether the node matches the editor's filters (<see cref="EditorViewModel.IsFilterActive"/>), so a tree can
    /// highlight it apart from the groups shown only because a match is inside them; false when no filter is set.
    /// </summary>
    public bool IsFilterMatch
    {
        get => isFilterMatch;
        internal set
        {
            if (isFilterMatch != value)
            {
                isFilterMatch = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFilterMatch)));
            }
        }
    }

    /// <summary>Gets the group that holds this node, or null for a top-level node.</summary>
    public TokenNodeViewModel? Parent { get; }

    /// <summary>Gets the tokens and groups this group holds, in document order; empty for a token.</summary>
    public IReadOnlyList<TokenNodeViewModel> Children => children;

    /// <summary>Gets or sets whether the tree shows this group's children. Groups start collapsed.</summary>
    public bool IsExpanded
    {
        get => isExpanded;
        set
        {
            if (isExpanded == value)
            {
                return;
            }

            isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            expandedChanged(this);
        }
    }
}

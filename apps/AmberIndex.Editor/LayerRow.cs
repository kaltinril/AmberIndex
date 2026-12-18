namespace AmberIndex.Editor;

using System.ComponentModel;
using System.Windows.Input;
using AmberIndex.Editor.Core;

/// <summary>
/// One row of the layers list: a layer of the stack with its move and remove buttons. The list shows the highest
/// priority first; the name, the unsaved dot and the active mark follow the layer itself.
/// </summary>
public sealed class LayerRow : INotifyPropertyChanged
{
    internal LayerRow(EditorLayer layer, bool isTop, bool isBase, ICommand moveUp, ICommand moveDown, ICommand remove)
    {
        Layer = layer;
        IsBase = isBase;
        MoveUpCommand = moveUp;
        MoveDownCommand = moveDown;
        RemoveCommand = remove;
        CanMoveUp = !isTop;
        CanMoveDown = !isBase;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the layer.</summary>
    public EditorLayer Layer { get; }

    /// <summary>Gets whether it is the base, the lowest layer, which every other overrides.</summary>
    public bool IsBase { get; }

    /// <summary>Gets whether it can move up (it is not the top layer).</summary>
    public bool CanMoveUp { get; }

    /// <summary>Gets whether it can move down (it is not the base).</summary>
    public bool CanMoveDown { get; }

    /// <summary>Gets the command that moves it up, above the layer over it, so it overrides that one.</summary>
    public ICommand MoveUpCommand { get; }

    /// <summary>Gets the command that moves it down, below the layer under it.</summary>
    public ICommand MoveDownCommand { get; }

    /// <summary>Gets the command that takes it out of the stack, asking first when it has unsaved changes.</summary>
    public ICommand RemoveCommand { get; }

    /// <summary>Gets what a screen reader says for the row.</summary>
    public string AccessibleName => Layer.FileName + (IsBase ? ", base layer" : ", layer") + (Layer.IsActive ? ", active" : string.Empty);

    /// <summary>Gets the move up button's name.</summary>
    public string MoveUpName => "Move " + Layer.FileName + " up";

    /// <summary>Gets the move down button's name.</summary>
    public string MoveDownName => "Move " + Layer.FileName + " down";

    /// <summary>Gets the remove button's name.</summary>
    public string RemoveName => "Remove " + Layer.FileName + " from the stack";

    /// <summary>Gets the row's tooltip.</summary>
    public string Tip => IsBase
        ? Layer.FileName + ": the base layer; every layer above overrides it. Select a layer to add tokens to it."
        : Layer.FileName + ": overrides the layers below it. Select a layer to add tokens to it.";

    // The rows stay when another layer becomes active; the name says which one is.
    internal void RaiseActiveChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AccessibleName)));
}

/// <summary>A choice of the layer filter: a layer, or none for every layer.</summary>
/// <param name="Layer">The layer a token must be defined by, or <see langword="null"/> for any.</param>
/// <param name="Label">What the dropdown shows.</param>
public sealed record LayerChoice(EditorLayer? Layer, string Label)
{
    /// <inheritdoc/>
    public override string ToString() => Label;
}

/// <summary>A value the selected token overrides, as the inspector lists it.</summary>
/// <param name="FileName">The layer whose value it is.</param>
/// <param name="Value">The value as that file writes it, in words.</param>
public sealed record OverriddenRow(string FileName, string Value)
{
    /// <summary>Gets what a screen reader says for the row.</summary>
    public string AccessibleName => "Overrides " + FileName + ", " + Value;
}

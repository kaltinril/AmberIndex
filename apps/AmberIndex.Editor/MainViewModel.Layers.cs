namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Input;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;

/// <content>
/// The stack of open files: the layers list (highest priority first), adding, removing and moving layers, the layer
/// filter's choices, and what the inspector says about the layer that defines the selected token.
/// </content>
public sealed partial class MainViewModel
{
    /// <summary>The layer filter's choice for every layer.</summary>
    public const string AllLayers = "All layers";

    private IReadOnlyList<LayerRow> layerRows = [];
    private IReadOnlyList<LayerChoice> layerChoices = [];
    private IReadOnlyList<OverriddenRow> overriddenRows = [];
    private DelegateCommand? addLayerCommand;
    private DelegateCommand? removeLayerCommand;
    private DelegateCommand? moveLayerUpCommand;
    private DelegateCommand? moveLayerDownCommand;

    /// <summary>Gets the command that adds a token file on top of the stack.</summary>
    public ICommand AddLayerCommand => addLayerCommand ??= new DelegateCommand(() => Run(AddLayerAsync), () => HasFile);

    /// <summary>Gets the command that removes the active layer, asking first when it has unsaved changes.</summary>
    public ICommand RemoveLayerCommand => removeLayerCommand ??= new DelegateCommand(
        () => Run(() => Editor.ActiveLayer is { } layer ? RemoveLayerAsync(layer) : Task.FromResult(false)),
        () => Editor.IsStack);

    /// <summary>Gets the command that moves the active layer up the stack.</summary>
    public ICommand MoveLayerUpCommand => moveLayerUpCommand ??= new DelegateCommand(
        () => MoveActiveLayer(1),
        () => Editor.ActiveLayer is { } layer && Editor.Layers.Count > 1 && Editor.Layers[^1] != layer);

    /// <summary>Gets the command that moves the active layer down the stack.</summary>
    public ICommand MoveLayerDownCommand => moveLayerDownCommand ??= new DelegateCommand(
        () => MoveActiveLayer(-1),
        () => Editor.ActiveLayer is { } layer && Editor.Layers.Count > 1 && Editor.Layers[0] != layer);

    /// <summary>Gets the layers list's rows, the highest priority (the top layer) first; empty with one file open.</summary>
    public IReadOnlyList<LayerRow> LayerRows => layerRows;

    /// <summary>Gets or sets the row of the active layer; selecting a row makes its layer active.</summary>
    public LayerRow? SelectedLayerRow
    {
        get
        {
            foreach (var row in layerRows)
            {
                if (row.Layer == Editor.ActiveLayer)
                {
                    return row;
                }
            }

            return null;
        }

        set
        {
            // A list given new rows clears its selection, which changes nothing here.
            if (value is not null && IndexOf(value.Layer) >= 0)
            {
                Editor.ActiveLayer = value.Layer;
            }
        }
    }

    /// <summary>Gets the file tab's count of layers, such as <c>2 layers</c>; empty with one file open.</summary>
    public string LayerCountText => Editor.IsStack ? Editor.Layers.Count + " layers" : string.Empty;

    /// <summary>Gets the layer filter's choices: every layer, then each layer, the highest priority first.</summary>
    public IReadOnlyList<LayerChoice> LayerChoices => layerChoices;

    /// <summary>Gets or sets the layer filter's choice; <see cref="AllLayers"/> clears it.</summary>
    public LayerChoice? SelectedLayerChoice
    {
        get
        {
            foreach (var choice in layerChoices)
            {
                if (choice.Layer == Editor.FilterLayer)
                {
                    return choice;
                }
            }

            return null;
        }

        set
        {
            if (value is not null && (value.Layer is null || IndexOf(value.Layer) >= 0))
            {
                Editor.FilterLayer = value.Layer;
            }
        }
    }

    /// <summary>Gets what the problems panel says when there are none.</summary>
    public string NoProblemsText => Editor.IsStack ? "The files have no errors or warnings." : "The file has no errors or warnings.";

    /// <summary>Gets whether the inspector shows the layer that defines the selected token (two or more files are open).</summary>
    public bool HasLayerInfo => Editor.Details?.Layer is not null;

    /// <summary>Gets the name of the file that defines the selected token, whose value is the one shown.</summary>
    public string DefiningLayerText => Editor.Details?.Layer?.FileName ?? string.Empty;

    /// <summary>Gets the values the selected token overrides, the nearest layer first.</summary>
    public IReadOnlyList<OverriddenRow> OverriddenRows => overriddenRows;

    /// <summary>Gets whether the selected token overrides a value of a layer below.</summary>
    public bool HasOverridden => overriddenRows.Count > 0;

    /// <summary>Adds a token file on top of the stack, as Add layer does; a file that cannot be read is reported, not thrown.</summary>
    /// <returns>Whether a layer was added.</returns>
    public async Task<bool> AddLayerAsync()
    {
        try
        {
            if (await Editor.AddLayerAsync().ConfigureAwait(true))
            {
                SetFileNote(null, isError: false);
                return true;
            }

            if (Editor.LayerMessage is { } message)
            {
                Toasts.Show(ToastKind.Warning, message);
            }
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            SetFileNote("Could not add the layer: " + exception.Message, isError: true);
            Toasts.Show(ToastKind.Error, "Could not add the layer: " + exception.Message);
        }

        return false;
    }

    /// <summary>Removes a layer from the stack, as its remove button does, asking first when it has unsaved changes.</summary>
    /// <param name="layer">The layer.</param>
    /// <returns>Whether it was removed.</returns>
    public async Task<bool> RemoveLayerAsync(EditorLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (!Editor.IsStack || IndexOf(layer) < 0)
        {
            return false;
        }

        var name = layer.FileName;
        if (!await Editor.RemoveLayerAsync(layer).ConfigureAwait(true))
        {
            return false;
        }

        Toasts.Show(ToastKind.Info, "Removed " + name + " from the stack");
        return true;
    }

    /// <summary>Moves a layer up (toward the top, which wins) or down the stack, as its arrow buttons do.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="steps">Places to move: positive up, negative down.</param>
    /// <returns>Whether it moved.</returns>
    public bool MoveLayer(EditorLayer layer, int steps)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var index = IndexOf(layer);
        var target = index + steps;
        if (index < 0 || target < 0 || target >= Editor.Layers.Count || steps == 0)
        {
            return false;
        }

        Editor.MoveLayer(layer, target);
        return true;
    }

    private bool MoveActiveLayer(int steps) => Editor.ActiveLayer is { } layer && MoveLayer(layer, steps);

    private int IndexOf(EditorLayer layer)
    {
        for (var i = 0; i < Editor.Layers.Count; i++)
        {
            if (Editor.Layers[i] == layer)
            {
                return i;
            }
        }

        return -1;
    }

    // The rows are rebuilt when the stack changes; a change of the active layer only moves the list's selection and renames
    // the rows for a screen reader.
    private void RefreshLayers()
    {
        var layers = Editor.Layers;
        var rows = new List<LayerRow>();
        var choices = new List<LayerChoice> { new(null, AllLayers) };
        if (layers.Count > 1)
        {
            for (var i = layers.Count - 1; i >= 0; i--)
            {
                var layer = layers[i];
                rows.Add(new LayerRow(
                    layer,
                    isTop: i == layers.Count - 1,
                    isBase: i == 0,
                    new DelegateCommand(() => MoveLayer(layer, 1), () => IndexOf(layer) is var at && at >= 0 && at < Editor.Layers.Count - 1),
                    new DelegateCommand(() => MoveLayer(layer, -1), () => IndexOf(layer) > 0),
                    new DelegateCommand(() => Run(() => RemoveLayerAsync(layer)), () => Editor.IsStack)));
                choices.Add(new LayerChoice(layer, layer.FileName));
            }
        }

        layerRows = rows;
        layerChoices = choices;
        OnPropertyChanged(nameof(LayerRows));
        OnPropertyChanged(nameof(SelectedLayerRow));
        OnPropertyChanged(nameof(LayerChoices));
        OnPropertyChanged(nameof(SelectedLayerChoice));
        OnPropertyChanged(nameof(LayerCountText));
        OnPropertyChanged(nameof(NoProblemsText));
        OnPropertyChanged(nameof(WindowTitle));
        addLayerCommand?.RaiseCanExecuteChanged();
        RaiseLayerCommands();
        ShowProblems();
    }

    private void RaiseLayerCommands()
    {
        removeLayerCommand?.RaiseCanExecuteChanged();
        moveLayerUpCommand?.RaiseCanExecuteChanged();
        moveLayerDownCommand?.RaiseCanExecuteChanged();
    }

    private void LoadLayerInfo(TokenDetails? details)
    {
        var rows = new List<OverriddenRow>();
        foreach (var overridden in details?.Overridden ?? [])
        {
            rows.Add(new OverriddenRow(overridden.Layer.FileName, ValueSummary.Format(details!.Type, overridden.ValueJson)));
        }

        overriddenRows = rows;
    }

    private static string Names(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => names[0],
        _ => string.Join(", ", System.Linq.Enumerable.Take(names, names.Count - 1)) + " and " + names[^1],
    };
}

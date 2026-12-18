using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <content>
/// The stack of open files (F19.2): an ordered list of layers, a later one overriding an earlier one by path and aliases
/// resolving after the merge (DTCG Resolver Module 2025.10), one of them active. One open file is a stack of one layer.
/// </content>
public sealed partial class EditorViewModel
{
    private List<EditorLayer> layers = [];
    private EditorLayer? activeLayer;
    private EditorLayer? filterLayer;

    /// <summary>
    /// Gets the open files in stack order, the base first: a later layer overrides an earlier one by path. One open file
    /// is one layer; empty when none is open.
    /// </summary>
    public IReadOnlyList<EditorLayer> Layers => layers;

    /// <summary>Gets whether two or more files are open as a stack, when a view shows which layer defines what.</summary>
    public bool IsStack => layers.Count > 1;

    /// <summary>
    /// Gets or sets the layer <see cref="AddToken"/> and <see cref="AddGroup"/> write into, and <see cref="SaveAsAsync"/>
    /// saves; the one <see cref="FileName"/>, <see cref="IsUntitled"/> and <see cref="Document"/> describe. Opening a file
    /// or adding a layer makes it active. Null only when no file is open.
    /// </summary>
    /// <remarks>An edit of a token or group that exists goes to the layer that defines it, whichever is active.</remarks>
    /// <exception cref="ArgumentException">The layer is null or not one of <see cref="Layers"/>.</exception>
    public EditorLayer? ActiveLayer
    {
        get => activeLayer;
        set
        {
            var layer = InStack(value);
            if (layer == activeLayer)
            {
                return;
            }

            var wasUntitled = IsUntitled;
            SetActive(layer);
            RaiseActiveChanged(wasUntitled);
        }
    }

    /// <summary>
    /// Gets why the last <see cref="AddLayerAsync"/> did not add the file it was given (the file is already a layer), to
    /// show the user; null after any other outcome.
    /// </summary>
    public string? LayerMessage { get; private set; }

    /// <summary>
    /// Asks the user for a token file and puts it on top of the stack, so it overrides every layer below it, and makes it
    /// active. The selection, the expansion and the filters stay; the undo history is cleared, since a step recorded
    /// without the new file could leave its aliases naming nothing. With no file open, opens it as <see cref="OpenAsync"/> does.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// <see langword="false"/> when the user cancels the pick, the file is already a layer (<see cref="LayerMessage"/> says
    /// so; known only when the head identifies its files), or another file command is still running.
    /// </returns>
    /// <remarks>What the head throws for a file it cannot read reaches the caller, with the stack unchanged.</remarks>
    public async Task<bool> AddLayerAsync(CancellationToken cancellationToken = default)
    {
        if (layers.Count == 0)
        {
            return await OpenAsync(cancellationToken).ConfigureAwait(true);
        }

        if (fileCommandRunning)
        {
            return false;
        }

        SetLayerMessage(null);
        if (await ReadLayerAsync(cancellationToken).ConfigureAwait(true) is not { } layer)
        {
            return false;
        }

        // Equal identities are one file: two layers saving into it would overwrite each other.
        if (layer.File is { } file && layers.Find(open => file.Equals(open.File)) is { } same)
        {
            SetLayerMessage(same.FileName + " is already open in this stack.");
            return false;
        }

        // Re-read: the stack may have been closed or replaced while the head asked for the file.
        if (layers.Count == 0)
        {
            Show(layer);
            return true;
        }

        ChangeStack(() =>
        {
            tokens.AddLayer(layer.Document);
            layers.Add(layer);
            SetActive(layer);
        }, clearsHistory: true);
        return true;
    }

    /// <summary>
    /// Takes a layer out of the stack, asking first when it has unsaved changes, so what the layers below define shows
    /// again. The layer below it becomes active when it was. The undo history is cleared, since its steps may have changed
    /// the removed file.
    /// </summary>
    /// <param name="layer">The layer; one of <see cref="Layers"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="false"/> when the user keeps the changes, or another file command is running.</returns>
    /// <exception cref="ArgumentException"><paramref name="layer"/> is not one of <see cref="Layers"/>.</exception>
    /// <exception cref="InvalidOperationException">It is the only layer: <see cref="CloseAsync"/> closes it.</exception>
    public async Task<bool> RemoveLayerAsync(EditorLayer layer, CancellationToken cancellationToken = default)
    {
        InStack(layer);
        if (layers.Count == 1)
        {
            throw new InvalidOperationException("The only open file is closed, not removed from the stack.");
        }

        if (fileCommandRunning || !await MayDiscardAsync([layer], cancellationToken).ConfigureAwait(true) || fileCommandRunning
            || !layers.Contains(layer) || layers.Count == 1)
        {
            return false;
        }

        ChangeStack(() =>
        {
            var index = layers.IndexOf(layer);
            tokens.RemoveLayer(index);
            layers.RemoveAt(index);
            if (layer == activeLayer)
            {
                SetActive(layers[Math.Max(0, index - 1)]);
            }

            layer.IsActive = false;
        }, clearsHistory: true);

        // The filter goes with its layer, and with the stack: one file defines everything.
        if (layer == filterLayer || layers.Count == 1)
        {
            FilterLayer = null;
        }

        return true;
    }

    /// <summary>
    /// Moves a layer to another place in the stack, so it overrides the layers below its new place and is overridden by
    /// those above. No file changes, so it is not an undo step; the history stays, as its steps name the layers they
    /// changed, not their places.
    /// </summary>
    /// <param name="layer">The layer; one of <see cref="Layers"/>.</param>
    /// <param name="toIndex">Its index in <see cref="Layers"/> afterwards.</param>
    /// <exception cref="ArgumentException"><paramref name="layer"/> is not one of <see cref="Layers"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="toIndex"/> is not an index of <see cref="Layers"/>.</exception>
    public void MoveLayer(EditorLayer layer, int toIndex)
    {
        InStack(layer);
        ArgumentOutOfRangeException.ThrowIfNegative(toIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(toIndex, layers.Count);
        var from = layers.IndexOf(layer);
        if (from == toIndex)
        {
            return;
        }

        ChangeStack(() =>
        {
            tokens.MoveLayer(from, toIndex);
            layers.RemoveAt(from);
            layers.Insert(toIndex, layer);
        }, clearsHistory: false);
    }

    /// <summary>
    /// Gets or sets the layer a token must be defined by to match (<see cref="TokenInfo.LayerIndex"/>), which follows the
    /// layer when the stack is reordered; null for any. Groups never match it. Removing the layer, or every other one,
    /// clears it.
    /// </summary>
    /// <exception cref="ArgumentException">The layer is not one of <see cref="Layers"/>.</exception>
    public EditorLayer? FilterLayer
    {
        get => filterLayer;
        set
        {
            if (value is not null)
            {
                InStack(value);
            }

            SetFilter(ref filterLayer, value, nameof(FilterLayer));
        }
    }

    // The layer an edit of the node changes: the one that defines it. For a group, a property (groupMember, such as
    // "$description") is the one the latest layer writing it sets, so that layer is edited, else the group's own.
    private EditorLayer LayerOf(TokenNodeViewModel node, string? groupMember = null)
    {
        if (node.IsGroup && groupMember is not null)
        {
            for (var i = node.LayerIndex; i >= 0; i--)
            {
                if (layers[i].TryGetWritten(node.Path, out var group))
                {
                    if (WrittenJson.TokenValue(group) is not null)
                    {
                        // A token below the group is replaced by it whole, properties and all.
                        break;
                    }

                    if (group.TryGetProperty(groupMember, out _))
                    {
                        return layers[i];
                    }
                }
            }
        }

        return layers[node.LayerIndex];
    }

    private EditorLayer? DefiningLayer(TokenInfo info) => IsStack && !info.IsGroup ? layers[info.LayerIndex] : null;

    // What the layers below the defining one write at the path, nearest first; a group in a layer below is replaced, not
    // overridden, so it is not listed.
    private List<OverriddenValue> OverriddenBy(TokenInfo info)
    {
        var overridden = new List<OverriddenValue>();
        if (DefiningLayer(info) is null)
        {
            return overridden;
        }

        for (var i = info.LayerIndex - 1; i >= 0; i--)
        {
            if (layers[i].TryGetWritten(info.Path, out var token) && WrittenJson.TokenValue(token) is { } value)
            {
                overridden.Add(new OverriddenValue(layers[i], value));
            }
        }

        return overridden;
    }

    private EditorLayer InStack(EditorLayer? layer) =>
        layer is not null && layers.Contains(layer)
            ? layer
            : throw new ArgumentException("The layer is not one of the editor's open files.", nameof(layer));

    // Changes the stack, or reloads a layer (stackChanged false: the layers stay as they are), and shows the result once:
    // the set's events during the change only mark a refresh, and the tree keeps the selection (or the nearest group above
    // it) and the expansion.
    private void ChangeStack(Action change, bool clearsHistory, bool stackChanged = true)
    {
        var (wasStack, wasActive, wasUntitled) = (IsStack, activeLayer, IsUntitled);
        var selected = selectedNode?.Path;
        var expanded = ExpandedPaths();

        // A document changed outside the view model before this change still clears the history, once the versions are
        // marked below.
        var stale = ChangedOutside();
        editing = true;
        try
        {
            change();
        }
        finally
        {
            editing = false;
            refreshPending = false;
            MarkHistoryVersions();
        }

        if (clearsHistory || stale)
        {
            ClearHistory();
        }

        if (stackChanged)
        {
            OnPropertyChanged(nameof(Layers));
        }

        if (IsStack != wasStack)
        {
            OnPropertyChanged(nameof(IsStack));
        }

        if (activeLayer != wasActive)
        {
            RaiseActiveChanged(wasUntitled);
        }

        Rebuild(selected, expanded, orAncestor: true);
        RaiseIfDirtyChanged();
    }

    private void SetActive(EditorLayer? layer)
    {
        if (activeLayer is not null)
        {
            activeLayer.IsActive = false;
        }

        activeLayer = layer;
        if (layer is not null)
        {
            layer.IsActive = true;
        }
    }

    private void RaiseActiveChanged(bool wasUntitled)
    {
        OnPropertyChanged(nameof(ActiveLayer));
        OnPropertyChanged(nameof(FileName));
        OnPropertyChanged(nameof(Document));
        if (IsUntitled != wasUntitled)
        {
            OnPropertyChanged(nameof(IsUntitled));
        }
    }

    private void SetLayerMessage(string? message)
    {
        if (!string.Equals(LayerMessage, message, StringComparison.Ordinal))
        {
            LayerMessage = message;
            OnPropertyChanged(nameof(LayerMessage));
        }
    }
}

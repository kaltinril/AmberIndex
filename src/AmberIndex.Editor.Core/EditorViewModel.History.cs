using System;
using System.Collections.Generic;
using System.IO;

namespace AmberIndex.Editor.Core;

/// <content>
/// Undo and redo (F19.1): each edit the view model applies is one step holding, for each layer it changed, the bytes it
/// replaced and the bytes it wrote, so undoing puts back the exact text from before the edit and redoing the exact text
/// after it.
/// </content>
public sealed partial class EditorViewModel
{
    // Each step holds only the changed span of the text, so the bound keeps a long session's memory small.
    private const int MaxHistory = 1000;

    private readonly List<EditStep> undoSteps = [];
    private readonly List<EditStep> redoSteps = [];
    private EditStep? pendingStep;
    private bool reportedCanUndo;
    private bool reportedCanRedo;
    private string? reportedUndoDescription;
    private string? reportedRedoDescription;
    private HashSet<string>? lastExpansion;
    private string? stepSelectionAfter;

    /// <summary>Gets whether <see cref="Undo"/> has a step to undo.</summary>
    public bool CanUndo => undoSteps.Count > 0;

    /// <summary>Gets whether <see cref="Redo"/> has a step to redo.</summary>
    public bool CanRedo => redoSteps.Count > 0;

    /// <summary>
    /// Gets what <see cref="Undo"/> will undo, for a menu item or tooltip, such as <c>Undo rename Enemy.Speed</c>; null when
    /// there is nothing to undo.
    /// </summary>
    public string? UndoDescription => undoSteps.Count > 0 ? "Undo " + undoSteps[^1].Description : null;

    /// <summary>
    /// Gets what <see cref="Redo"/> will redo, such as <c>Redo rename Enemy.Speed</c>; null when there is nothing to redo.
    /// </summary>
    public string? RedoDescription => redoSteps.Count > 0 ? "Redo " + redoSteps[^1].Description : null;

    /// <summary>
    /// Gets the step <see cref="Undo"/> would undo, as an identity to compare (two edits with the same description are
    /// two steps), so an Undo offered for one edit undoes only that edit; null when there is nothing to undo.
    /// </summary>
    public object? UndoStep => undoSteps.Count > 0 ? undoSteps[^1] : null;

    /// <summary>
    /// Undoes the last edit made through the view model, putting back the exact bytes from before it in every layer it
    /// changed, and selects what was selected before it.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> when there is nothing to undo, or a document was changed outside the view model since,
    /// which clears the history and leaves the documents unchanged.
    /// </returns>
    /// <remarks>
    /// Every edit kind is a step: value, typed value, description, type, deprecation, alias, add, delete, rename, move and
    /// duplicate. A new edit clears what could be redone; opening, starting or closing a file and adding or removing a layer
    /// clear the history; saving keeps it (<see cref="IsDirty"/> compares the bytes with the saved ones), and so does
    /// reordering the layers, since a step names the layers it changed rather than their places.
    /// </remarks>
    public bool Undo() => Step(undo: true);

    /// <summary>Redoes the last undone edit, writing the document's exact bytes from after it, and selects what it selected.</summary>
    /// <returns>As for <see cref="Undo"/>, with nothing to redo.</returns>
    public bool Redo() => Step(undo: false);

    private bool Step(bool undo)
    {
        var from = undo ? undoSteps : redoSteps;
        if (from.Count == 0)
        {
            return false;
        }

        var step = from[^1];

        // Every layer's text is worked out before any changes, so a step applies to all of its layers or to none.
        var texts = new byte[step.Changes.Count][];
        var changedOutside = ChangedOutside();
        for (var i = 0; i < texts.Length; i++)
        {
            if (changedOutside || step.Changes[i].Apply(undo) is not { } text)
            {
                ClearHistory();
                return false;
            }

            texts[i] = text;
        }

        editing = true;
        try
        {
            for (var i = 0; i < texts.Length; i++)
            {
                tokens.Reload(layers.IndexOf(step.Changes[i].Layer), new MemoryStream(texts[i], writable: false));
            }
        }
        finally
        {
            editing = false;
            refreshPending = false;
            MarkHistoryVersions();
        }

        from.RemoveAt(from.Count - 1);
        (undo ? redoSteps : undoSteps).Add(step);
        var expanded = ExpandedPaths();
        expanded.UnionWith(undo ? step.ExpandedBefore : step.ExpandedAfter);
        Rebuild(undo ? step.SelectedBefore : step.SelectedAfter, expanded, orAncestor: true);
        RaiseIfDirtyChanged();
        RaiseHistoryChanged();
        return true;
    }

    // before holds each layer's text from before the edit, in the layers' order.
    private void Record(string description, List<byte[]> before, string? selectedBefore, HashSet<string> expandedBefore)
    {
        var changes = new List<LayerChange>();
        for (var i = 0; i < layers.Count; i++)
        {
            // A layer the edit left alone still has the very array taken before it.
            if (!ReferenceEquals(before[i], layers[i].CurrentBytes()) && LayerChange.Between(layers[i], before[i], layers[i].CurrentBytes()) is { } change)
            {
                changes.Add(change);
            }
        }

        if (changes.Count == 0)
        {
            return;
        }

        var step = new EditStep(description, changes, selectedBefore, SharedExpansion(expandedBefore));
        undoSteps.Add(step);
        if (undoSteps.Count > MaxHistory)
        {
            undoSteps.RemoveAt(0);
        }

        redoSteps.Clear();
        pendingStep = step;
    }

    // The selection and expansion an edit ends with are known once the tree is rebuilt after it.
    private void FinishStep()
    {
        if (pendingStep is { } step)
        {
            step.SelectedAfter = stepSelectionAfter ?? selectedNode?.Path;
            step.ExpandedAfter = SharedExpansion(ExpandedPaths());
            pendingStep = null;
        }

        stepSelectionAfter = null;

        RaiseHistoryChanged();
    }

    /// <summary>Gets how many distinct expansion records the history holds, for the tests of its memory.</summary>
    internal int DistinctExpansionRecords
    {
        get
        {
            var records = new HashSet<HashSet<string>>(ReferenceEqualityComparer.Instance);
            foreach (var step in undoSteps)
            {
                records.Add(step.ExpandedBefore);
                records.Add(step.ExpandedAfter);
            }

            foreach (var step in redoSteps)
            {
                records.Add(step.ExpandedBefore);
                records.Add(step.ExpandedAfter);
            }

            return records.Count;
        }
    }

    // Most edits leave the expansion as it was, so a step shares the record of the step before it instead of a copy.
    private HashSet<string> SharedExpansion(HashSet<string> expanded)
    {
        if (lastExpansion is not null && lastExpansion.SetEquals(expanded))
        {
            return lastExpansion;
        }

        return lastExpansion = expanded;
    }

    // A document at another version than the history left it at was changed outside the view model.
    private bool ChangedOutside() => layers.Exists(layer => layer.Document.Version != layer.HistoryVersion);

    private void MarkHistoryVersions()
    {
        foreach (var layer in layers)
        {
            layer.HistoryVersion = layer.Document.Version;
        }
    }

    private void ClearHistory()
    {
        undoSteps.Clear();
        redoSteps.Clear();
        pendingStep = null;
        RaiseHistoryChanged();
    }

    private void RaiseHistoryChanged()
    {
        if (reportedCanUndo != CanUndo)
        {
            reportedCanUndo = CanUndo;
            OnPropertyChanged(nameof(CanUndo));
        }

        if (reportedCanRedo != CanRedo)
        {
            reportedCanRedo = CanRedo;
            OnPropertyChanged(nameof(CanRedo));
        }

        if (!string.Equals(reportedUndoDescription, UndoDescription, StringComparison.Ordinal))
        {
            reportedUndoDescription = UndoDescription;
            OnPropertyChanged(nameof(UndoDescription));
        }

        if (!string.Equals(reportedRedoDescription, RedoDescription, StringComparison.Ordinal))
        {
            reportedRedoDescription = RedoDescription;
            OnPropertyChanged(nameof(RedoDescription));
        }
    }

    // What an edit did to one layer. Keeps only the span that differs: the bytes before and after it are shared with the
    // document.
    private sealed class LayerChange(EditorLayer layer, int offset, byte[] before, byte[] after)
    {
        public EditorLayer Layer { get; } = layer;

        public static LayerChange? Between(EditorLayer layer, byte[] before, byte[] after)
        {
            var prefix = before.AsSpan().CommonPrefixLength(after);
            var suffix = 0;
            var most = Math.Min(before.Length, after.Length) - prefix;
            while (suffix < most && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
            {
                suffix++;
            }

            return prefix == before.Length && prefix == after.Length
                ? null
                : new LayerChange(layer, prefix, before.AsSpan(prefix, before.Length - prefix - suffix).ToArray(), after.AsSpan(prefix, after.Length - prefix - suffix).ToArray());
        }

        // The layer's whole text with the change undone or redone; null when its text is not the one the change left.
        public byte[]? Apply(bool undo)
        {
            var (remove, insert) = undo ? (after, before) : (before, after);
            var current = Layer.CurrentBytes();
            if (offset + remove.Length > current.Length || !current.AsSpan(offset, remove.Length).SequenceEqual(remove))
            {
                return null;
            }

            var next = new byte[current.Length - remove.Length + insert.Length];
            current.AsSpan(0, offset).CopyTo(next);
            insert.CopyTo(next.AsSpan(offset));
            current.AsSpan(offset + remove.Length).CopyTo(next.AsSpan(offset + insert.Length));
            return next;
        }
    }

    private sealed class EditStep(string description, List<LayerChange> changes, string? selectedBefore, HashSet<string> expandedBefore)
    {
        public string Description { get; } = description;

        public List<LayerChange> Changes { get; } = changes;

        public string? SelectedBefore { get; } = selectedBefore;

        public HashSet<string> ExpandedBefore { get; } = expandedBefore;

        public string? SelectedAfter { get; set; }

        public HashSet<string> ExpandedAfter { get; set; } = [];
    }
}

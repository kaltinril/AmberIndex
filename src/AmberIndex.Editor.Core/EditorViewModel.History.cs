using System;
using System.Collections.Generic;
using System.IO;

namespace AmberIndex.Editor.Core;

/// <content>
/// Undo and redo (F19.1): each edit the view model applies is one step holding the bytes it replaced and the bytes it
/// wrote, so undoing puts back the exact text from before the edit and redoing the exact text after it.
/// </content>
public sealed partial class EditorViewModel
{
    // Each step holds only the changed span of the text, so the bound keeps a long session's memory small.
    private const int MaxHistory = 1000;

    private readonly List<EditStep> undoSteps = [];
    private readonly List<EditStep> redoSteps = [];
    private EditStep? pendingStep;
    private int historyVersion;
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
    /// Undoes the last edit made through the view model, putting back the document's exact bytes from before it, and
    /// selects what was selected before it.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> when there is nothing to undo, or the document was changed outside the view model since,
    /// which clears the history and leaves the document unchanged.
    /// </returns>
    /// <remarks>
    /// Every edit kind is a step: value, typed value, description, type, deprecation, alias, add, delete, rename, move and
    /// duplicate. A new edit clears what could be redone; opening, starting or closing a file clears the history, and
    /// saving keeps it (<see cref="IsDirty"/> compares the document's bytes with the saved ones).
    /// </remarks>
    public bool Undo() => Step(undo: true);

    /// <summary>Redoes the last undone edit, writing the document's exact bytes from after it, and selects what it selected.</summary>
    /// <returns>As for <see cref="Undo"/>, with nothing to redo.</returns>
    public bool Redo() => Step(undo: false);

    private bool Step(bool undo)
    {
        var from = undo ? undoSteps : redoSteps;
        if (from.Count == 0 || Document is not { } document)
        {
            return false;
        }

        var step = from[^1];
        var (remove, insert) = undo ? (step.After, step.Before) : (step.Before, step.After);
        var current = CurrentBytes(document);
        if (document.Version != historyVersion
            || step.Offset + remove.Length > current.Length
            || !current.AsSpan(step.Offset, remove.Length).SequenceEqual(remove))
        {
            ClearHistory();
            return false;
        }

        var next = new byte[current.Length - remove.Length + insert.Length];
        current.AsSpan(0, step.Offset).CopyTo(next);
        insert.CopyTo(next.AsSpan(step.Offset));
        current.AsSpan(step.Offset + remove.Length).CopyTo(next.AsSpan(step.Offset + insert.Length));
        editing = true;
        try
        {
            tokens.Reload(0, new MemoryStream(next, writable: false));
        }
        finally
        {
            editing = false;
            refreshPending = false;
            historyVersion = document.Version;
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

    // Keeps only the span that differs: the edit's text with the bytes before and after it shared with the document.
    private void Record(string description, byte[] before, byte[] after, string? selectedBefore, HashSet<string> expandedBefore)
    {
        var prefix = before.AsSpan().CommonPrefixLength(after);
        var suffix = 0;
        var most = Math.Min(before.Length, after.Length) - prefix;
        while (suffix < most && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
        {
            suffix++;
        }

        if (prefix == before.Length && prefix == after.Length)
        {
            return;
        }

        var step = new EditStep(
            description,
            prefix,
            before.AsSpan(prefix, before.Length - prefix - suffix).ToArray(),
            after.AsSpan(prefix, after.Length - prefix - suffix).ToArray(),
            selectedBefore,
            SharedExpansion(expandedBefore));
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

    private void ResetHistory(TokenDocument? document)
    {
        historyVersion = document?.Version ?? 0;
        ClearHistory();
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

    private sealed class EditStep(string description, int offset, byte[] before, byte[] after, string? selectedBefore, HashSet<string> expandedBefore)
    {
        public string Description { get; } = description;

        public int Offset { get; } = offset;

        public byte[] Before { get; } = before;

        public byte[] After { get; } = after;

        public string? SelectedBefore { get; } = selectedBefore;

        public HashSet<string> ExpandedBefore { get; } = expandedBefore;

        public string? SelectedAfter { get; set; }

        public HashSet<string> ExpandedAfter { get; set; } = [];
    }
}

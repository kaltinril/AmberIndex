namespace AmberIndex.Editor;

using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;

/// <content>
/// The edits the view's buttons, menus, shortcuts and fields run: each through the editor core, so it is one undo step
/// and changes only the text it affects; a refusal is a warning toast with the library's reason.
/// </content>
public sealed partial class MainViewModel
{
    /// <summary>
    /// Gets or sets how the view writes text to the system clipboard; <see langword="null"/> (no view, or a host with no
    /// clipboard) records the text in <see cref="LastCopied"/> only.
    /// </summary>
    public Func<string, Task>? ClipboardWriter { get; set; }

    /// <summary>Gets the text last copied with <see cref="CopyAsync"/>, or <see langword="null"/>.</summary>
    public string? LastCopied { get; private set; }

    /// <summary>Undoes the last edit, saying what it undid.</summary>
    /// <returns>Whether there was an edit to undo.</returns>
    public bool Undo()
    {
        var description = Editor.UndoDescription;
        if (!Editor.Undo())
        {
            return false;
        }

        SetFileNote(null, isError: false);
        Toasts.Show(ToastKind.Info, "Undid " + Step(description, "Undo "));
        return true;
    }

    /// <summary>Redoes the last undone edit, saying what it redid.</summary>
    /// <returns>Whether there was an edit to redo.</returns>
    public bool Redo()
    {
        var description = Editor.RedoDescription;
        if (!Editor.Redo())
        {
            return false;
        }

        SetFileNote(null, isError: false);
        Toasts.Show(ToastKind.Info, "Redid " + Step(description, "Redo "));
        return true;
    }

    /// <summary>Renames the selection, as <see cref="RenameAtAsync"/> renames a path.</summary>
    /// <param name="newName">The new name.</param>
    /// <returns>Whether it was renamed (or kept its name).</returns>
    public Task<bool> RenameAsync(string newName)
    {
        ArgumentNullException.ThrowIfNull(newName);
        return Editor.SelectedNode is { } node ? RenameAtAsync(node.Path, newName) : Task.FromResult(false);
    }

    /// <summary>Deletes the selection; the toast that says so offers to undo it.</summary>
    /// <returns>Whether it was deleted.</returns>
    public bool DeleteSelected()
    {
        if (Editor.SelectedNode is not { } node)
        {
            return false;
        }

        var path = node.Path;
        MessageAt(add: false);
        if (!Edited(Editor.DeleteSelected()))
        {
            return false;
        }

        OfferUndo("Deleted " + path);
        return true;
    }

    /// <summary>Copies the selection right after itself, verbatim, and selects the copy.</summary>
    /// <returns>Whether the copy was added.</returns>
    public bool DuplicateSelected()
    {
        if (Editor.SelectedNode is not { } node)
        {
            return false;
        }

        var path = node.Path;
        MessageAt(add: false);
        if (!Edited(Editor.DuplicateSelected()))
        {
            return false;
        }

        Toasts.Show(ToastKind.Success, "Duplicated " + path + " as " + Editor.SelectedNode?.Path);
        return true;
    }

    /// <summary>
    /// Moves the selection into a group (the empty string for the top level); the toast offers to undo it. When the move
    /// rewrites references elsewhere, the prompt lists them first and the move waits for Apply.
    /// </summary>
    /// <param name="parentPath">The group it moves into.</param>
    /// <returns>Whether it moved.</returns>
    public async Task<bool> MoveSelectedAsync(string parentPath)
    {
        ArgumentNullException.ThrowIfNull(parentPath);
        if (IsPromptOpen || Editor.SelectedNode is not { } node || (node.Parent?.Path ?? string.Empty) == parentPath)
        {
            return false;
        }

        var path = node.Path;
        var target = parentPath.Length == 0 ? "the top level" : parentPath;
        if (!await ConfirmRewritesAsync(Editor.PreviewMove(path, parentPath), "Move " + path + " into " + target + "?").ConfigureAwait(true)
            || (Editor.SelectedNode?.Path != path && !Editor.Select(path)))
        {
            return false;
        }

        MessageAt(add: false);
        if (!Edited(Editor.MoveSelected(parentPath)))
        {
            return false;
        }

        OfferUndo("Moved " + path + " to " + target);
        return true;
    }

    // A rename or move that rewrites references outside the item lists them and waits for Apply; one that rewrites none,
    // or that the library refuses, goes ahead at once (the real edit then says why it is refused, as it always has).
    private Task<bool> ConfirmRewritesAsync(RelocationPreview preview, string title)
    {
        if (preview.Error is not null || preview.Rewrites.Count == 0)
        {
            return Task.FromResult(true);
        }

        var rows = new RewriteRow[preview.Rewrites.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new RewriteRow(preview.Rewrites[i], Editor.IsStack);
        }

        var text = rows.Length == 1 ? "It rewrites this reference:" : "It rewrites these " + rows.Length + " references:";
        return Ask(title, text, "Apply", "Cancel", destructive: false, rows, CancellationToken.None);
    }

    /// <summary>
    /// Writes a form editor's committed value into the token the editor was made for, which may no longer be the
    /// selection (the commit comes when the editor loses the keyboard, after another row was clicked).
    /// </summary>
    /// <param name="path">The token the editor was made for.</param>
    /// <param name="value">The typed value.</param>
    /// <returns>Whether it was written (or was already the value).</returns>
    public bool CommitTypedValue(string path, object value)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(value);
        if (Editor.Document is null)
        {
            return false;
        }

        MessageAt(add: false);
        return Edited(Editor.EditTypedValue(path, value));
    }

    /// <summary>Makes the selected token an alias of another token.</summary>
    /// <param name="targetPath">The token the alias names.</param>
    /// <returns>Whether it was written.</returns>
    public bool SetAlias(string targetPath)
    {
        ArgumentNullException.ThrowIfNull(targetPath);
        if (Editor.SelectedNode is null)
        {
            return false;
        }

        MessageAt(add: false);
        return Edited(Editor.SetAlias(targetPath));
    }

    /// <summary>Replaces the selected token's alias with the value it resolves to.</summary>
    /// <returns>Whether it was written.</returns>
    public bool DetachAlias()
    {
        if (Editor.SelectedNode is null)
        {
            return false;
        }

        MessageAt(add: false);
        return Edited(Editor.DetachAlias());
    }

    /// <summary>Selects and shows the token the selected alias names.</summary>
    /// <returns>Whether there was a target to go to.</returns>
    public bool GoToAliasTarget() => Editor.Details?.Uses is [var first, ..] && first.Exists && Editor.Reveal(first.Path);

    /// <summary>Copies text to the clipboard and says what was copied.</summary>
    /// <param name="text">The text.</param>
    /// <param name="what">What it is, for the toast, such as "path Enemy.Speed".</param>
    /// <returns>A task that completes once the clipboard has the text.</returns>
    public async Task CopyAsync(string text, string what)
    {
        ArgumentNullException.ThrowIfNull(text);
        LastCopied = text;
        try
        {
            if (ClipboardWriter is { } write)
            {
                await write(text).ConfigureAwait(true);
            }

            Toasts.Show(ToastKind.Info, "Copied " + what);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            Toasts.Show(ToastKind.Error, "Could not copy: " + exception.Message);
        }
    }

    private static string Step(string? description, string prefix) =>
        description is not null && description.StartsWith(prefix, StringComparison.Ordinal) ? description[prefix.Length..] : description ?? "the last edit";

    // The toast's Undo undoes this edit only while it is still the last one (the same step, not one that reads the same);
    // after another edit it would undo that one.
    private void OfferUndo(string message)
    {
        var step = Editor.UndoStep;
        Toasts.Show(ToastKind.Info, message, "Undo", () =>
        {
            if (step is not null && ReferenceEquals(Editor.UndoStep, step))
            {
                Undo();
            }
            else
            {
                Toasts.Show(ToastKind.Warning, "Other edits came after it; use Undo in the toolbar to step back through them.");
            }
        });
    }

    private void Apply()
    {
        MessageAt(add: false);
        Edited(Editor.EditValue(ValueText));
    }

    private void RenameFromBox() => _ = RenameAsync(RenameText);

    private void DeleteFromButton() => DeleteSelected();

    // A refusal from another section may carry the same message, which raises no change of its own.
    private void MessageAt(bool add)
    {
        messageAtAdd = add;
        OnPropertyChanged(nameof(EditSectionMessage));
        OnPropertyChanged(nameof(AddSectionMessage));
    }

    // An applied edit replaces the last save's outcome, a failure included, with the file's state; a refused one says why
    // in a warning toast (and, for the add dialog, inline).
    private bool Edited(bool applied)
    {
        if (applied)
        {
            SetFileNote(null, isError: false);
        }
        else if (!messageAtAdd && Editor.EditMessage is { } message)
        {
            Toasts.Show(ToastKind.Warning, message);
        }

        return applied;
    }
}

namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// File access for a head with no file system of its own (the browser): open through the system's file picker; a save
/// writes back into the file it is for when the platform gave a writable handle to it, and otherwise downloads the bytes
/// under the file's name. Save as asks for a file to write when the platform can, and otherwise downloads under the
/// suggested name. Either way the bytes are exactly the editor's.
/// </summary>
/// <remarks>
/// A file is identified by its writable handle (<see cref="OpenedFile.File"/>), one per pick, so each layer of a stack
/// saves through its own; a file with no handle has no identity, so picking the same file twice cannot be recognized.
/// </remarks>
internal sealed class PickerFileAccess : IFileAccess
{
    private readonly IFilePicker picker;

    // A file dropped on the view, which the next open takes instead of asking (for that one open only).
    private PickedFile? dropped;

    /// <param name="picker">The platform's file picker, writable handles and download.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picker"/> is <see langword="null"/>.</exception>
    public PickerFileAccess(IFilePicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        this.picker = picker;
    }

    /// <summary>
    /// Runs an open (the toolbar's, which asks about unsaved changes first) that takes a file dropped on the view instead
    /// of asking for one. When the open never asks (the user kept their changes), the dropped file is forgotten.
    /// </summary>
    /// <param name="file">The dropped file; with no writable handle, saving it downloads.</param>
    /// <param name="open">The open, such as <c>MainViewModel.OpenAsync</c>.</param>
    /// <returns>What the open returned.</returns>
    public async Task<bool> OpenDroppedAsync(PickedFile file, Func<Task<bool>> open)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(open);
        dropped = file;
        try
        {
            return await open().ConfigureAwait(true);
        }
        finally
        {
            dropped = null;
        }
    }

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        var picked = dropped ?? await picker.OpenAsync(cancellationToken).ConfigureAwait(false);
        dropped = null;
        return picked is null ? null : new OpenedFile(picked.Name, picked.Content, picked.Writable);
    }

    public async Task<bool> SaveAsync(object? file, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (file is not IWritableFile target)
        {
            picker.Download(name, content.Span);
            return true;
        }

        await target.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<SavedFile?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, IReadOnlyCollection<object> openElsewhere, CancellationToken cancellationToken)
    {
        // A download leaves no handle, so later saves of the file download too.
        if (!picker.CanChooseSaveTarget)
        {
            picker.Download(suggestedName, content.Span);
            return new SavedFile(suggestedName);
        }

        var chosen = await picker.ChooseSaveTargetAsync(suggestedName, cancellationToken).ConfigureAwait(false);
        if (chosen is null)
        {
            return null;
        }

        await chosen.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        return new SavedFile(chosen.Name, chosen);
    }
}

namespace AmberIndex.Editor;

using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// File access for a head with no file system of its own (the browser): open through the system's file picker; save
/// writes back into the file last opened or saved as when the platform gave a writable handle to it, and otherwise
/// downloads the bytes under the file's name. Save as asks for a file to write when the platform can, and otherwise
/// downloads under the suggested name. Either way the bytes are exactly the editor's.
/// </summary>
internal sealed class PickerFileAccess : IFileAccess
{
    private readonly IFilePicker picker;

    // Where a save writes: the writable file last opened or saved as, or null when that file can only be downloaded.
    private IWritableFile? target;

    /// <param name="picker">The platform's file picker, writable handles and download.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picker"/> is <see langword="null"/>.</exception>
    public PickerFileAccess(IFilePicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        this.picker = picker;
    }

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        var picked = await picker.OpenAsync(cancellationToken).ConfigureAwait(false);
        if (picked is null)
        {
            return null;
        }

        target = picked.Writable;
        return new OpenedFile(picked.Name, picked.Content);
    }

    public async Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (target is null)
        {
            picker.Download(name, content.Span);
            return true;
        }

        await target.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (!picker.CanChooseSaveTarget)
        {
            picker.Download(suggestedName, content.Span);
            target = null;
            return suggestedName;
        }

        var chosen = await picker.ChooseSaveTargetAsync(suggestedName, cancellationToken).ConfigureAwait(false);
        if (chosen is null)
        {
            return null;
        }

        // The chosen file becomes the save target only once it holds the bytes, as on the desktop.
        await chosen.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        target = chosen;
        return chosen.Name;
    }
}

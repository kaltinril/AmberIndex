using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <content>
/// External changes (F19.7): a layer's file changed, or went away, outside the editor. The head watches the files and
/// says what each now holds; the editor decides, so the decision needs no disk to test.
/// </content>
public sealed partial class EditorViewModel
{
    private readonly HashSet<EditorLayer> askingReload = [];

    /// <summary>
    /// Applies what a layer's file holds after a change outside the editor. Content the editor last read or wrote (its own
    /// save), or that the user chose to keep over, changes nothing. A layer with no unsaved changes is reloaded in place,
    /// keeping the selection and the expansion; one with unsaved changes asks the head's <see cref="IUserPrompt"/> whether
    /// to reload (losing them) or keep the editor's version, which then stays unsaved and is not asked about again for the
    /// same content. A file that is gone leaves its layer open and unsaved, so a save writes it back; one that comes back
    /// as it was keeps the edits without asking. After the editor's own save of the layer threw, its file may hold part of
    /// that write, so changes to it are ignored until a save of it succeeds.
    /// </summary>
    /// <param name="layer">The layer whose file changed; one that is no longer open is ignored.</param>
    /// <param name="content">The file's bytes now, or <see langword="null"/> when it no longer exists.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>
    /// What it did; <see cref="ExternalChange.Busy"/> while this layer's question is shown or a file command is running,
    /// when the head should tell it again later.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// A reload clears the undo history, as any change made outside the view model does. Without a prompt (the constructor
    /// without one) the editor's version is kept.
    /// </remarks>
    public async Task<ExternalChange> ApplyExternalChangeAsync(EditorLayer layer, byte[]? content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layer);
        // After a failed save the file may hold part of the editor's own write (the head's message named the backup), which
        // is not someone else's change to reload or report.
        if (!layers.Contains(layer) || layer.WriteFailed)
        {
            return ExternalChange.None;
        }

        if (fileCommandRunning || askingReload.Contains(layer))
        {
            return ExternalChange.Busy;
        }

        if (content is null)
        {
            if (layer.IsMissing)
            {
                return ExternalChange.None;
            }

            layer.MarkMissing();
            RaiseIfDirtyChanged();
            return ExternalChange.Missing;
        }

        if (!layer.IsMissing && layer.SavedBytes.AsSpan().SequenceEqual(content))
        {
            return ExternalChange.None;
        }

        // Moved away and back as it was: nothing changed on disk, so edits are kept without asking.
        if (layer.CameBackUnchanged(content))
        {
            layer.MarkBack();
            RaiseIfDirtyChanged();
            return ExternalChange.None;
        }

        if (layer.CurrentBytes().AsSpan().SequenceEqual(content))
        {
            layer.MarkOnDisk(content);
            RaiseIfDirtyChanged();
            return ExternalChange.None;
        }

        if (layer.HasEditsSinceDisk)
        {
            bool reload;
            askingReload.Add(layer);
            try
            {
                reload = prompt is not null && await prompt.ConfirmReloadAsync(layer.FileName, cancellationToken).ConfigureAwait(true);
            }
            finally
            {
                askingReload.Remove(layer);
            }

            // The layer may have been closed while the user decided.
            if (!layers.Contains(layer))
            {
                return ExternalChange.None;
            }

            if (!reload)
            {
                layer.MarkOnDisk(content);
                RaiseIfDirtyChanged();
                return ExternalChange.KeptMine;
            }
        }

        ChangeStack(
            () =>
            {
                tokens.Reload(layers.IndexOf(layer), new MemoryStream(content, writable: false));
                layer.MarkOnDisk(content);
            },
            clearsHistory: true,
            stackChanged: false);
        return ExternalChange.Reloaded;
    }
}

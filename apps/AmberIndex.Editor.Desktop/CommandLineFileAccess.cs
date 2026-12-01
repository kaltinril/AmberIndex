namespace AmberIndex.Editor.Desktop;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// Opens the token file named on the command line and saves back to it. Until the desktop head has an open dialog
/// (T04.3.2, an owner decision), that file is the only one it offers: the first request reads it and later requests are
/// cancelled.
/// </summary>
internal sealed class CommandLineFileAccess(string? path) : IFileAccess
{
    private string? pending = path;
    private string? opened;

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        var next = pending;
        pending = null;
        if (next is null)
        {
            return null;
        }

        // The editor resumes on the game loop's synchronization context (EditorGame), so this read may finish anywhere.
        var content = await File.ReadAllBytesAsync(next, cancellationToken).ConfigureAwait(false);
        opened = next;
        return new OpenedFile(Path.GetFileName(next), content);
    }

    public async Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (opened is null)
        {
            return false;
        }

        // Write a sibling file and move it over the original, so a failed write never leaves a token file half written.
        var full = Path.GetFullPath(opened);
        var temporary = Path.Combine(Path.GetDirectoryName(full) ?? string.Empty, "." + Path.GetFileName(full) + ".saving");
        await File.WriteAllBytesAsync(temporary, content, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, full, overwrite: true);
        return true;
    }
}

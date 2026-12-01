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

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (opened is null)
        {
            return Task.FromResult(false);
        }

        // In place, so the file keeps its attributes, permissions, hard links and symbolic link (phase-04 Decisions).
        InPlaceFileWriter.Write(opened, content.Span);
        return Task.FromResult(true);
    }
}

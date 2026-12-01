using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// File access for heads with a file system: the head chooses a path (an open dialog, a command-line argument), the
/// chosen file is read, and a save writes back into the file last opened, in place (<see cref="InPlaceFileWriter"/>).
/// </summary>
/// <param name="choosePath">Asks the user for a file; returns its path, or <see langword="null"/> when the user cancels.</param>
internal sealed class FileSystemFileAccess(Func<CancellationToken, Task<string?>> choosePath) : IFileAccess
{
    private string? opened;

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        var path = await choosePath(cancellationToken).ConfigureAwait(false);
        if (path is null)
        {
            return null;
        }

        // The path becomes the save target only once its bytes are read, so a file that cannot be read leaves saving
        // pointed at the file still open in the editor.
        var content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        opened = path;
        return new OpenedFile(Path.GetFileName(path), content);
    }

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (opened is null)
        {
            return Task.FromResult(false);
        }

        InPlaceFileWriter.Write(opened, content.Span);
        return Task.FromResult(true);
    }
}

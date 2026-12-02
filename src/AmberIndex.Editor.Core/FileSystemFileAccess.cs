using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// File access for heads with a file system: the head chooses a path (an open dialog, a command-line argument), the
/// chosen file is read, and a save writes back into the file last opened or saved as, in place
/// (<see cref="InPlaceFileWriter"/>). Save as writes into the chosen file, creating it when it does not exist.
/// </summary>
/// <param name="choosePath">Asks the user for a file; returns its path, or <see langword="null"/> when the user cancels.</param>
/// <param name="chooseSavePath">
/// Asks the user where to save, offering the suggested name; returns the path, or <see langword="null"/> when the user
/// cancels. It asks before naming an existing file, as a system's save dialog does.
/// </param>
internal sealed class FileSystemFileAccess(Func<CancellationToken, Task<string?>> choosePath, Func<string, CancellationToken, Task<string?>> chooseSavePath) : IFileAccess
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

    public async Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var path = await chooseSavePath(suggestedName, cancellationToken).ConfigureAwait(false);
        if (path is null)
        {
            return null;
        }

        // An existing file the user chose to replace is written in place, so it keeps its attributes, permissions and
        // links, as a save does. The path becomes the save target only once it holds the bytes.
        if (File.Exists(path))
        {
            InPlaceFileWriter.Write(path, content.Span);
        }
        else
        {
            InPlaceFileWriter.Create(path, content.Span);
        }

        opened = path;
        return Path.GetFileName(path);
    }
}

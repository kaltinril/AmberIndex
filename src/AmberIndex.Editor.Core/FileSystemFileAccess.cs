using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// File access for heads with a file system: the head chooses a path (an open dialog, a command-line argument), the
/// chosen file is read, and a save writes back into the file it is for, in place (<see cref="InPlaceFileWriter"/>), or
/// creates it again when it was deleted since. Save as writes into the chosen file, creating it when it does not exist.
/// Files are identified by <see cref="FilePath"/>.
/// </summary>
/// <param name="choosePath">Asks the user for a file; returns its path, or <see langword="null"/> when the user cancels.</param>
/// <param name="chooseSavePath">
/// Asks the user where to save, offering the suggested name; returns the path, or <see langword="null"/> when the user
/// cancels. It asks before naming an existing file, as a system's save dialog does.
/// </param>
internal sealed class FileSystemFileAccess(Func<CancellationToken, Task<string?>> choosePath, Func<string, CancellationToken, Task<string?>> chooseSavePath) : IFileAccess
{
    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        var path = await choosePath(cancellationToken).ConfigureAwait(false);
        if (path is null)
        {
            return null;
        }

        var content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return new OpenedFile(Path.GetFileName(path), content, new FilePath(path));
    }

    public Task<bool> SaveAsync(object? file, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (file is not FilePath path)
        {
            return Task.FromResult(false);
        }

        // A file deleted or renamed away since it was opened is written again where it was, so its layer can still be saved.
        if (File.Exists(path.Full))
        {
            InPlaceFileWriter.Write(path.Full, content.Span);
        }
        else
        {
            InPlaceFileWriter.Create(path.Full, content.Span);
        }

        return Task.FromResult(true);
    }

    public async Task<SavedFile?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, IReadOnlyCollection<object> openElsewhere, CancellationToken cancellationToken)
    {
        var path = await chooseSavePath(suggestedName, cancellationToken).ConfigureAwait(false);
        if (path is null)
        {
            return null;
        }

        var file = new FilePath(path);
        if (openElsewhere.Contains(file))
        {
            throw new IOException(Path.GetFileName(path) + " is open as another layer; choose another file.");
        }

        // An existing file the user chose to replace is written in place, so it keeps its attributes, permissions and
        // links, as a save does.
        if (File.Exists(path))
        {
            InPlaceFileWriter.Write(path, content.Span);
        }
        else
        {
            InPlaceFileWriter.Create(path, content.Span);
        }

        return new SavedFile(Path.GetFileName(path), file);
    }
}

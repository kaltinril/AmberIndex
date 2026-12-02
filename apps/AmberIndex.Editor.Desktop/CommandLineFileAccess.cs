namespace AmberIndex.Editor.Desktop;

using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// The desktop head's file access: the token file named on the command line opens first, and every later open shows
/// the operating system's open dialog (<see cref="NativeOpenDialog"/>); save as shows its save dialog
/// (<see cref="NativeSaveDialog"/>). Reading, saving in place and creating a file are the editor core's
/// (<see cref="FileSystemFileAccess"/>).
/// </summary>
internal sealed class CommandLineFileAccess : IFileAccess
{
    private readonly FileSystemFileAccess files;
    private readonly Func<CancellationToken, Task<string?>> chooseFile;
    private string? startupPath;

    public CommandLineFileAccess(string? path)
        : this(path, NativeOpenDialog.ChooseAsync, NativeSaveDialog.ChooseAsync)
    {
    }

    /// <param name="path">The file named on the command line, opened first without asking.</param>
    /// <param name="chooseFile">Asks the user for a file: the system's open dialog, or a stand-in in tests.</param>
    /// <param name="chooseSaveFile">
    /// Asks the user where to save, offering a name: the system's save dialog, or a stand-in in tests and snapshots.
    /// </param>
    internal CommandLineFileAccess(string? path, Func<CancellationToken, Task<string?>> chooseFile, Func<string, CancellationToken, Task<string?>> chooseSaveFile)
    {
        startupPath = path;
        this.chooseFile = chooseFile;
        files = new FileSystemFileAccess(ChoosePathAsync, chooseSaveFile);
    }

    /// <summary>Gets whether the next open takes the command-line file instead of asking.</summary>
    public bool HasStartupFile => startupPath is not null;

    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) => files.OpenAsync(cancellationToken);

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        files.SaveAsync(name, content, cancellationToken);

    public Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        files.SaveAsAsync(suggestedName, content, cancellationToken);

    /// <summary>Returns the command-line file the first time, and asks through the dialog every later time.</summary>
    internal Task<string?> ChoosePathAsync(CancellationToken cancellationToken)
    {
        var path = startupPath;
        startupPath = null;
        return path is not null ? Task.FromResult<string?>(path) : chooseFile(cancellationToken);
    }
}

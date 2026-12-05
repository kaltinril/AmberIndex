namespace AmberIndex.Editor.Desktop;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// The desktop head's file access: the token file named on the command line opens first, and every later open shows
/// the system's open dialog, and save as its save dialog, through Avalonia's storage provider (<c>StoragePickers</c>).
/// Reading, saving in place with a backup and creating a file are the editor core's (<see cref="FileSystemFileAccess"/>).
/// A recent file opens through <see cref="NextPath"/>, and each file opened or saved as is reported (the recent files
/// list keeps them).
/// </summary>
internal sealed class CommandLineFileAccess : IFileAccess
{
    private readonly FileSystemFileAccess files;
    private readonly Func<CancellationToken, Task<string?>> chooseFile;
    private readonly Func<string, CancellationToken, Task<string?>> chooseSaveFile;
    private string? startupPath;
    private string? chosenPath;
    private string? chosenSavePath;

    /// <param name="path">The file named on the command line, opened first without asking.</param>
    /// <param name="chooseFile">Asks the user for a file: the system's open dialog, or a stand-in in tests and snapshots.</param>
    /// <param name="chooseSaveFile">
    /// Asks the user where to save, offering a name: the system's save dialog, or a stand-in in tests and snapshots.
    /// </param>
    internal CommandLineFileAccess(string? path, Func<CancellationToken, Task<string?>> chooseFile, Func<string, CancellationToken, Task<string?>> chooseSaveFile)
    {
        startupPath = path;
        this.chooseFile = chooseFile;
        this.chooseSaveFile = chooseSaveFile;
        files = new FileSystemFileAccess(ChoosePathAsync, ChooseSavePathAsync);
    }

    /// <summary>
    /// Gets or sets where an open looks for a path before asking (after the command-line file): the desktop shell's
    /// pending recent file, which it queues only for the one open it runs.
    /// </summary>
    internal Func<string?>? NextPath { get; set; }

    /// <summary>Raised with the full path of each file opened.</summary>
    public event Action<string>? FileOpened;

    /// <summary>Raised with the full path of each file saved as.</summary>
    public event Action<string>? FileSavedAs;

    /// <summary>Gets whether the next open takes the command-line file instead of asking.</summary>
    public bool HasStartupFile => startupPath is not null;

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        chosenPath = null;
        var opened = await files.OpenAsync(cancellationToken).ConfigureAwait(true);
        if (opened is not null && chosenPath is { } path)
        {
            FileOpened?.Invoke(Path.GetFullPath(path));
        }

        return opened;
    }

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        files.SaveAsync(name, content, cancellationToken);

    public async Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        chosenSavePath = null;
        var saved = await files.SaveAsAsync(suggestedName, content, cancellationToken).ConfigureAwait(true);
        if (saved is not null && chosenSavePath is { } path)
        {
            FileSavedAs?.Invoke(Path.GetFullPath(path));
        }

        return saved;
    }

    /// <summary>
    /// Returns the command-line file the first time, a recent file being opened, or else asks through the dialog.
    /// </summary>
    internal async Task<string?> ChoosePathAsync(CancellationToken cancellationToken)
    {
        var path = startupPath ?? NextPath?.Invoke();
        startupPath = null;
        chosenPath = path ?? await chooseFile(cancellationToken).ConfigureAwait(true);
        return chosenPath;
    }

    private async Task<string?> ChooseSavePathAsync(string suggestedName, CancellationToken cancellationToken)
    {
        chosenSavePath = await chooseSaveFile(suggestedName, cancellationToken).ConfigureAwait(true);
        return chosenSavePath;
    }
}

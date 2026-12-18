namespace AmberIndex.Editor.Desktop;

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// The desktop head's file access: the token files named on the command line open first, one per open (the first as
/// the base, the rest as the layers added on it), and every later open shows the system's open dialog, and save as its
/// save dialog, through Avalonia's storage provider (<c>StoragePickers</c>).
/// Reading, saving in place with a backup and creating a file are the editor core's (<see cref="FileSystemFileAccess"/>).
/// A recent file opens through <see cref="NextPath"/>, and each file opened or saved as is reported (the recent files
/// list keeps them).
/// </summary>
internal sealed class CommandLineFileAccess : IFileAccess
{
    private readonly FileSystemFileAccess files;
    private readonly Func<CancellationToken, Task<string?>> chooseFile;
    private readonly Func<string, CancellationToken, Task<string?>> chooseSaveFile;
    private readonly Queue<string> startupPaths;
    private string? chosenPath;
    private string? chosenSavePath;

    /// <param name="paths">The files named on the command line, in stack order, each opened once without asking.</param>
    /// <param name="chooseFile">Asks the user for a file: the system's open dialog, or a stand-in in tests and snapshots.</param>
    /// <param name="chooseSaveFile">
    /// Asks the user where to save, offering a name: the system's save dialog, or a stand-in in tests and snapshots.
    /// </param>
    internal CommandLineFileAccess(IEnumerable<string> paths, Func<CancellationToken, Task<string?>> chooseFile, Func<string, CancellationToken, Task<string?>> chooseSaveFile)
    {
        startupPaths = new Queue<string>(paths);
        this.chooseFile = chooseFile;
        this.chooseSaveFile = chooseSaveFile;
        files = new FileSystemFileAccess(ChoosePathAsync, ChooseSavePathAsync);
    }

    /// <summary>
    /// Gets or sets where an open looks for a path before asking (after the command-line files): the desktop shell's
    /// pending recent file, which it queues only for the one open it runs.
    /// </summary>
    internal Func<string?>? NextPath { get; set; }

    /// <summary>Raised with the full path of each file opened.</summary>
    public event Action<string>? FileOpened;

    /// <summary>Raised with the full path of each file saved as.</summary>
    public event Action<string>? FileSavedAs;

    /// <summary>Gets whether the next open takes a command-line file instead of asking.</summary>
    public bool HasStartupFile => startupPaths.Count > 0;

    /// <summary>Forgets the command-line files not opened yet, so the next open asks (one before them did not open).</summary>
    public void ForgetStartupFiles() => startupPaths.Clear();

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

    public Task<bool> SaveAsync(object? file, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        files.SaveAsync(file, name, content, cancellationToken);

    public async Task<SavedFile?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, IReadOnlyCollection<object> openElsewhere, CancellationToken cancellationToken)
    {
        chosenSavePath = null;
        var saved = await files.SaveAsAsync(suggestedName, content, openElsewhere, cancellationToken).ConfigureAwait(true);
        if (saved is not null && chosenSavePath is { } path)
        {
            FileSavedAs?.Invoke(Path.GetFullPath(path));
        }

        return saved;
    }

    /// <summary>
    /// Returns the next command-line file, a recent file being opened, or else asks through the dialog.
    /// </summary>
    internal async Task<string?> ChoosePathAsync(CancellationToken cancellationToken)
    {
        var path = startupPaths.Count > 0 ? startupPaths.Dequeue() : NextPath?.Invoke();
        chosenPath = path ?? await chooseFile(cancellationToken).ConfigureAwait(true);
        return chosenPath;
    }

    private async Task<string?> ChooseSavePathAsync(string suggestedName, CancellationToken cancellationToken)
    {
        chosenSavePath = await chooseSaveFile(suggestedName, cancellationToken).ConfigureAwait(true);
        return chosenSavePath;
    }
}

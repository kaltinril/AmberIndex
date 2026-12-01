namespace AmberIndex.Editor.Desktop;

using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// The desktop head's file access: the token file named on the command line opens first, and every later open shows
/// the operating system's open dialog (<see cref="NativeOpenDialog"/>). Reading and saving in place are the editor
/// core's (<see cref="FileSystemFileAccess"/>).
/// </summary>
internal sealed class CommandLineFileAccess : IFileAccess
{
    private readonly FileSystemFileAccess files;
    private string? startupPath;

    public CommandLineFileAccess(string? path)
    {
        startupPath = path;
        files = new FileSystemFileAccess(ChoosePathAsync);
    }

    /// <summary>Gets whether the next open takes the command-line file instead of asking.</summary>
    public bool HasStartupFile => startupPath is not null;

    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) => files.OpenAsync(cancellationToken);

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        files.SaveAsync(name, content, cancellationToken);

    private Task<string?> ChoosePathAsync(CancellationToken cancellationToken)
    {
        var path = startupPath;
        startupPath = null;
        return path is not null ? Task.FromResult<string?>(path) : NativeOpenDialog.ChooseAsync(cancellationToken);
    }
}

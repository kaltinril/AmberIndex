namespace AmberIndex.Editor.Desktop;

using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// Opens the token file named on the command line. Until the desktop head has an open dialog (T04.3.2, an owner
/// decision), that file is the only one it offers: the first request reads it and later requests are cancelled.
/// </summary>
internal sealed class CommandLineFileAccess(string? path) : IFileAccess
{
    private string? pending = path;

    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        var next = pending;
        pending = null;

        // Read synchronously: KNI runs no synchronization context, so an awaited read would resume the editor (and
        // raise its PropertyChanged) off the game thread.
        return Task.FromResult(next is null ? null : new OpenedFile(Path.GetFileName(next), File.ReadAllBytes(next)));
    }
}

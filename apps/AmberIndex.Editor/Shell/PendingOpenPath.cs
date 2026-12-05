namespace AmberIndex.Editor.Shell;

using System;
using System.Threading.Tasks;

/// <summary>
/// A path the next open takes instead of asking, for opening a recent file through the same open the toolbar runs (which
/// asks about unsaved changes first). The path lives only for that one open: when the user keeps their changes and the
/// open never asks for a file, it is forgotten, so a later Open still shows the dialog.
/// </summary>
public sealed class PendingOpenPath
{
    private string? path;

    /// <summary>Takes the queued path, or <see langword="null"/> when there is none; the file access calls this before asking.</summary>
    public string? Take()
    {
        var taken = path;
        path = null;
        return taken;
    }

    /// <summary>Runs an open with the path queued for it.</summary>
    /// <param name="path">The file to open.</param>
    /// <param name="open">The open, such as <c>MainViewModel.OpenAsync</c>.</param>
    /// <returns>What the open returned.</returns>
    public async Task<bool> OpenAsync(string path, Func<Task<bool>> open)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(open);
        this.path = path;
        try
        {
            return await open().ConfigureAwait(true);
        }
        finally
        {
            this.path = null;
        }
    }
}

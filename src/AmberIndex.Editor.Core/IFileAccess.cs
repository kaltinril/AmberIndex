using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// How an editor head lets the user pick a token file. Each head implements it for its platform (the desktop
/// file system and an open dialog, the browser's file picker), so the editor core holds no platform code.
/// </summary>
/// <remarks>
/// <see cref="EditorViewModel.OpenAsync"/> resumes on the caller's synchronization context, so an implementation may
/// complete on any thread, and the head must call it on a thread with a context that runs work on the UI thread (the
/// Gum head installs one for its game loop).
/// </remarks>
public interface IFileAccess
{
    /// <summary>Asks the user for a token file to open and reads it.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The file, or <see langword="null"/> when the user cancels.</returns>
    Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken);
}

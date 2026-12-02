using System;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// How an editor head lets the user pick a token file and save it. Each head implements it for its platform (the desktop
/// file system and an open dialog, the browser's file picker and a download), so the editor core holds no platform code.
/// </summary>
/// <remarks>
/// <see cref="EditorViewModel.OpenAsync"/>, <see cref="EditorViewModel.SaveAsync"/> and <see cref="EditorViewModel.SaveAsAsync"/> resume on the caller's synchronization context, so an implementation may
/// complete on any thread, and the head must call it on a thread with a context that runs work on the UI thread (the
/// Gum head installs one for its game loop).
/// </remarks>
public interface IFileAccess
{
    /// <summary>Asks the user for a token file to open and reads it.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The file, or <see langword="null"/> when the user cancels.</returns>
    Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Writes the open file's bytes back where it came from (the file the last <see cref="OpenAsync"/> read, or the last
    /// <see cref="SaveAsAsync"/> wrote, whichever came later), or where the platform cannot write files (the browser), offers
    /// them as a download.
    /// </summary>
    /// <param name="name">The open file's name, as <see cref="OpenedFile.Name"/> or <see cref="SaveAsAsync"/> gave it.</param>
    /// <param name="content">The bytes to write, exactly.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="false"/> when nothing was written: the user cancelled, or the head cannot save yet.</returns>
    Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>
    /// Asks the user where to save the open file and writes its bytes there, or where the platform cannot write files (the
    /// browser), offers them as a download; a later <see cref="SaveAsync"/> writes to the same file.
    /// </summary>
    /// <param name="suggestedName">The name to offer the user: the open file's name, or the editor's name for a new file.</param>
    /// <param name="content">The bytes to write, exactly.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// The name of the file written, to show the user; or <see langword="null"/> when nothing was written: the user
    /// cancelled, or the head cannot save yet.
    /// </returns>
    /// <remarks>Asking before replacing an existing file is the head's, as its system's save dialog does.</remarks>
    Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
}

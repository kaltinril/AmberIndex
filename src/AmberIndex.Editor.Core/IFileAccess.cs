using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// How an editor head lets the user pick a token file and save it. Each head implements it for its platform (the desktop
/// file system and an open dialog, the browser's file picker and a download), so the editor core holds no platform code.
/// </summary>
/// <remarks>
/// <para>
/// Several files may be open at once (<see cref="EditorViewModel.Layers"/>), so each save says which file it is for, with
/// the <see cref="OpenedFile.File"/> or <see cref="SavedFile.File"/> the head gave for it.
/// </para>
/// <para>
/// <see cref="EditorViewModel.OpenAsync"/>, <see cref="EditorViewModel.AddLayerAsync"/>, <see cref="EditorViewModel.SaveAsync"/>
/// and <see cref="EditorViewModel.SaveAsAsync"/> resume on the caller's synchronization context, so an implementation may
/// complete on any thread, and the head must call it on a thread with a context that runs work on the UI thread (Avalonia's
/// UI thread has one).
/// </para>
/// </remarks>
public interface IFileAccess
{
    /// <summary>Asks the user for a token file to open and reads it.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The file, or <see langword="null"/> when the user cancels.</returns>
    Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Writes an open file's bytes back where it came from, or where the platform cannot write files (the browser), offers
    /// them as a download.
    /// </summary>
    /// <param name="file">Which file: what <see cref="OpenAsync"/> or <see cref="SaveAsAsync"/> gave for it.</param>
    /// <param name="name">The file's name, as <see cref="OpenedFile.Name"/> or <see cref="SavedFile.Name"/> gave it.</param>
    /// <param name="content">The bytes to write, exactly.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="false"/> when nothing was written: the user cancelled, or the head cannot save yet.</returns>
    Task<bool> SaveAsync(object? file, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>
    /// Asks the user where to save an open file and writes its bytes there, or where the platform cannot write files (the
    /// browser), offers them as a download.
    /// </summary>
    /// <param name="suggestedName">The name to offer the user: the open file's name, or the editor's name for a new file.</param>
    /// <param name="content">The bytes to write, exactly.</param>
    /// <param name="openElsewhere">
    /// The files open as the stack's other layers. A head that can tell files apart (one with paths) refuses choosing one of
    /// them with an <see cref="System.IO.IOException"/> before anything is written, since two layers saving into one file
    /// would overwrite each other; the browser cannot compare picked files, so it does not.
    /// </param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// The file written, which later saves name; or <see langword="null"/> when nothing was written: the user cancelled, or
    /// the head cannot save yet.
    /// </returns>
    /// <remarks>Asking before replacing an existing file is the head's, as its system's save dialog does.</remarks>
    Task<SavedFile?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, IReadOnlyCollection<object> openElsewhere, CancellationToken cancellationToken);
}

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// How an editor head asks the user a question the editor cannot answer itself: whether to discard unsaved changes
/// before another file replaces the open ones or they are closed, and whether to reload a file changed outside the editor
/// over unsaved changes.
/// </summary>
public interface IUserPrompt
{
    /// <summary>Asks whether to discard the unsaved changes of one or more open files.</summary>
    /// <param name="fileNames">The names of the files with unsaved changes, to show the user; at least one.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> to discard them and go on; <see langword="false"/> to keep editing.</returns>
    Task<bool> ConfirmDiscardChangesAsync(IReadOnlyList<string> fileNames, CancellationToken cancellationToken);

    /// <summary>
    /// Asks, for an open file with unsaved changes whose file changed outside the editor, whether to reload it from the
    /// file (losing the changes) or keep the editor's version.
    /// </summary>
    /// <param name="fileName">The file's name, to show the user.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> to reload from the file; <see langword="false"/> to keep the editor's version.</returns>
    Task<bool> ConfirmReloadAsync(string fileName, CancellationToken cancellationToken);
}

using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// How an editor head asks the user a question the editor cannot answer itself: whether to discard unsaved changes
/// before another file replaces the open one or the file is closed.
/// </summary>
public interface IUserPrompt
{
    /// <summary>Asks whether to discard the open file's unsaved changes.</summary>
    /// <param name="fileName">The open file's name, to show the user.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> to discard them and go on; <see langword="false"/> to keep editing.</returns>
    Task<bool> ConfirmDiscardChangesAsync(string fileName, CancellationToken cancellationToken);
}

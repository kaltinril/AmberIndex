using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// How an editor head lets the user pick a token file. Each head implements it for its platform (the desktop
/// file system and an open dialog, the browser's file picker), so the editor core holds no platform code.
/// </summary>
public interface IFileAccess
{
    /// <summary>Asks the user for a token file to open and reads it.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The file, or <see langword="null"/> when the user cancels.</returns>
    Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken);
}

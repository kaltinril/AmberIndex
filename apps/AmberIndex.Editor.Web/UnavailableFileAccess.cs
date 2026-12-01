namespace AmberIndex.Editor.Web;

using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>Offers no file: the browser file picker (T04.3.2) waits for the web head to run (T04.2.4).</summary>
internal sealed class UnavailableFileAccess : IFileAccess
{
    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult<OpenedFile?>(null);
}

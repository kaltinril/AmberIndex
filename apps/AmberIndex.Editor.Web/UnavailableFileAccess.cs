namespace AmberIndex.Editor.Web;

using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// Offers no file and saves nothing: the browser file picker and download (T04.3.2, T04.7.2) wait for the web head to run
/// (T04.2.4).
/// </summary>
internal sealed class UnavailableFileAccess : IFileAccess
{
    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult<OpenedFile?>(null);

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

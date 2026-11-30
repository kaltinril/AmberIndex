using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core.Tests.Support;

/// <summary>An in-memory <see cref="IFileAccess"/> that answers each open request with the next queued file.</summary>
internal sealed class FakeFileAccess : IFileAccess
{
    private readonly Queue<OpenedFile?> files = new();

    public FakeFileAccess Returns(string name, string json) => Returns(name, Encoding.UTF8.GetBytes(json));

    public FakeFileAccess Returns(string name, byte[] content)
    {
        files.Enqueue(new OpenedFile(name, content));
        return this;
    }

    public FakeFileAccess Cancels()
    {
        files.Enqueue(null);
        return this;
    }

    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult(files.Dequeue());
}

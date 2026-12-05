using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Tests.Support;

/// <summary>
/// An in-memory <see cref="IFilePicker"/>: each open answers with the next queued file, each save target pick with the
/// next queued target, and every download is recorded. Nothing touches the disk or a browser.
/// </summary>
internal sealed class FakeFilePicker : IFilePicker
{
    private readonly Queue<PickedFile?> files = new();
    private readonly Queue<FakeWritableFile?> saveTargets = new();

    public bool CanChooseSaveTarget { get; set; }

    public List<(string Name, byte[] Content)> Downloads { get; } = [];

    public List<string> SuggestedNames { get; } = [];

    public FakeFilePicker Opens(string name, byte[] content, FakeWritableFile? writable = null)
    {
        files.Enqueue(new PickedFile(name, content, writable));
        return this;
    }

    public FakeFilePicker OpenCancelled()
    {
        files.Enqueue(null);
        return this;
    }

    public FakeFilePicker ChoosesSaveTarget(FakeWritableFile? target)
    {
        saveTargets.Enqueue(target);
        return this;
    }

    public Task<PickedFile?> OpenAsync(CancellationToken cancellationToken) => Task.FromResult(files.Dequeue());

    public Task<IWritableFile?> ChooseSaveTargetAsync(string suggestedName, CancellationToken cancellationToken)
    {
        SuggestedNames.Add(suggestedName);
        return Task.FromResult<IWritableFile?>(saveTargets.Dequeue());
    }

    public void Download(string name, ReadOnlySpan<byte> content) => Downloads.Add((name, content.ToArray()));
}

/// <summary>A writable file a fake picker hands out; records every write, or fails it.</summary>
internal sealed class FakeWritableFile(string name) : IWritableFile
{
    public string Name { get; } = name;

    public List<byte[]> Writes { get; } = [];

    public Exception? WriteFailure { get; set; }

    public Task WriteAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (WriteFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        Writes.Add(content.ToArray());
        return Task.CompletedTask;
    }
}

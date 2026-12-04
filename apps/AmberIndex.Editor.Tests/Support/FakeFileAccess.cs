using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

namespace AmberIndex.Editor.Tests.Support;

/// <summary>
/// An in-memory <see cref="IFileAccess"/>: each open answers with the next queued file, each save as with the next queued
/// name, and every save is recorded. Nothing touches the disk.
/// </summary>
internal sealed class FakeFileAccess : IFileAccess
{
    private readonly Queue<OpenedFile?> files = new();
    private readonly Queue<string?> saveAsNames = new();

    public List<(string Name, byte[] Content)> Saves { get; } = [];

    public Exception? SaveFailure { get; set; }

    // When set, each open throws it, as a file system or a system picker can.
    public Exception? OpenFailure { get; set; }

    // When set, each save waits for this task, so a test can act while the save runs.
    public TaskCompletionSource? SaveGate { get; set; }

    public FakeFileAccess Returns(string name, string json)
    {
        files.Enqueue(new OpenedFile(name, Encoding.UTF8.GetBytes(json)));
        return this;
    }

    public FakeFileAccess SavesAs(string? name)
    {
        saveAsNames.Enqueue(name);
        return this;
    }

    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) =>
        OpenFailure is { } failure ? Task.FromException<OpenedFile?>(failure) : Task.FromResult(files.Dequeue());

    public async Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (SaveFailure is { } failure)
        {
            throw failure;
        }

        Saves.Add((name, content.ToArray()));
        if (SaveGate is { } gate)
        {
            await gate.Task;
        }

        return true;
    }

    public Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var name = saveAsNames.Count > 0 ? saveAsNames.Dequeue() : null;
        if (name is not null)
        {
            Saves.Add((name, content.ToArray()));
        }

        return Task.FromResult(name);
    }
}

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core.Tests.Support;

/// <summary>
/// An in-memory <see cref="IFileAccess"/> that answers each open request with the next queued file and each save as
/// request with the next queued name, and records each save.
/// </summary>
internal sealed class FakeFileAccess : IFileAccess
{
    private readonly Queue<OpenedFile?> files = new();
    private readonly Queue<string?> saveAsNames = new();

    public List<(string Name, byte[] Content)> Saves { get; } = [];

    public List<(string SuggestedName, byte[] Content)> SaveAses { get; } = [];

    public bool CancelSaves { get; set; }

    // When set, each save and save as is recorded and then waits for this task, so a test can overlap calls.
    public TaskCompletionSource<bool>? SaveGate { get; set; }

    // When set, each open waits for this task before it answers, as a file dialog keeps an open running.
    public TaskCompletionSource? OpenGate { get; set; }

    public Exception? SaveFailure { get; set; }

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

    // The name the next save as answers with; null is a cancelled save as.
    public FakeFileAccess SavesAs(string? name)
    {
        saveAsNames.Enqueue(name);
        return this;
    }

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        if (OpenGate is { } gate)
        {
            await gate.Task;
        }

        return files.Dequeue();
    }

    public async Task<string?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        // Every request is recorded, a cancelled one included, as the user was asked either way.
        SaveAses.Add((suggestedName, content.ToArray()));
        var name = saveAsNames.Dequeue();
        if (name is null)
        {
            return null;
        }

        return SaveGate is { } gate && !await gate.Task ? null : name;
    }

    public Task<bool> SaveAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (SaveFailure is { } failure)
        {
            return Task.FromException<bool>(failure);
        }

        if (CancelSaves)
        {
            return Task.FromResult(false);
        }

        Saves.Add((name, content.ToArray()));
        return SaveGate?.Task ?? Task.FromResult(true);
    }
}

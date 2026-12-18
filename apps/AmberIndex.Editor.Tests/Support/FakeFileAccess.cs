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

    // The file each save was for, as Returns gave it.
    public List<object?> SavedFiles { get; } = [];

    // When set, the save of this file fails with SaveFailure; otherwise every save does.
    public object? FailingFile { get; set; }

    public Exception? SaveFailure { get; set; }

    // When set, each open throws it, as a file system or a system picker can.
    public Exception? OpenFailure { get; set; }

    // When set, each save waits for this task, so a test can act while the save runs.
    public TaskCompletionSource? SaveGate { get; set; }

    public FakeFileAccess Returns(string name, string json, object? file = null)
    {
        files.Enqueue(new OpenedFile(name, Encoding.UTF8.GetBytes(json), file));
        return this;
    }

    public FakeFileAccess Cancels()
    {
        files.Enqueue(null);
        return this;
    }

    public FakeFileAccess SavesAs(string? name)
    {
        saveAsNames.Enqueue(name);
        return this;
    }

    public Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken) =>
        OpenFailure is { } failure ? Task.FromException<OpenedFile?>(failure) : Task.FromResult(files.Dequeue());

    public async Task<bool> SaveAsync(object? file, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (SaveFailure is { } failure && (FailingFile is null || FailingFile.Equals(file)))
        {
            throw failure;
        }

        Saves.Add((name, content.ToArray()));
        SavedFiles.Add(file);
        if (SaveGate is { } gate)
        {
            await gate.Task;
        }

        return true;
    }

    public Task<SavedFile?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, IReadOnlyCollection<object> openElsewhere, CancellationToken cancellationToken)
    {
        var name = saveAsNames.Count > 0 ? saveAsNames.Dequeue() : null;
        if (name is null)
        {
            return Task.FromResult<SavedFile?>(null);
        }

        Saves.Add((name, content.ToArray()));
        SavedFiles.Add(name);
        return Task.FromResult<SavedFile?>(new SavedFile(name, name));
    }
}

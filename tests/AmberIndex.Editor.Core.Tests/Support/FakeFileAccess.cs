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
    private readonly Queue<SavedFile?> saveAsFiles = new();
    private readonly Dictionary<object, Exception> failures = [];

    public List<(string Name, byte[] Content)> Saves { get; } = [];

    // The identity of the file each save was for, as Returns or SavesAs gave it.
    public List<object?> SavedFiles { get; } = [];

    public List<(string SuggestedName, byte[] Content)> SaveAses { get; } = [];

    // The files the last save as was told are open as other layers.
    public IReadOnlyCollection<object> OpenElsewhere { get; private set; } = [];

    public bool CancelSaves { get; set; }

    // When set, each save and save as is recorded and then waits for this task, so a test can overlap calls.
    public TaskCompletionSource<bool>? SaveGate { get; set; }

    // When set, each open waits for this task before it answers, as a file dialog keeps an open running.
    public TaskCompletionSource? OpenGate { get; set; }

    public Exception? SaveFailure { get; set; }

    // When set, each save as throws it once the user has been asked, as a write to the chosen file that fails.
    public Exception? SaveAsFailure { get; set; }

    public FakeFileAccess Returns(string name, string json, object? file = null) => Returns(name, Encoding.UTF8.GetBytes(json), file);

    public FakeFileAccess Returns(string name, byte[] content, object? file = null)
    {
        files.Enqueue(new OpenedFile(name, content, file));
        return this;
    }

    public FakeFileAccess Cancels()
    {
        files.Enqueue(null);
        return this;
    }

    // The file the next save as answers with; a null name is a cancelled save as.
    public FakeFileAccess SavesAs(string? name, object? file = null)
    {
        saveAsFiles.Enqueue(name is null ? null : new SavedFile(name, file));
        return this;
    }

    // Makes every save of one file fail, or with null work again.
    public void FailsFor(object file, Exception? failure)
    {
        failures.Remove(file);
        if (failure is not null)
        {
            failures.Add(file, failure);
        }
    }

    public async Task<OpenedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        if (OpenGate is { } gate)
        {
            await gate.Task;
        }

        return files.Dequeue();
    }

    public async Task<SavedFile?> SaveAsAsync(string suggestedName, ReadOnlyMemory<byte> content, IReadOnlyCollection<object> openElsewhere, CancellationToken cancellationToken)
    {
        // Every request is recorded, a cancelled one included, as the user was asked either way.
        SaveAses.Add((suggestedName, content.ToArray()));
        OpenElsewhere = openElsewhere;
        if (SaveAsFailure is { } failure)
        {
            throw failure;
        }

        var saved = saveAsFiles.Dequeue();
        if (saved is null)
        {
            return null;
        }

        return SaveGate is { } gate && !await gate.Task ? null : saved;
    }

    public Task<bool> SaveAsync(object? file, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if ((SaveFailure ?? (file is null ? null : failures.GetValueOrDefault(file))) is { } failure)
        {
            return Task.FromException<bool>(failure);
        }

        if (CancelSaves)
        {
            return Task.FromResult(false);
        }

        Saves.Add((name, content.ToArray()));
        SavedFiles.Add(file);
        return SaveGate?.Task ?? Task.FromResult(true);
    }
}

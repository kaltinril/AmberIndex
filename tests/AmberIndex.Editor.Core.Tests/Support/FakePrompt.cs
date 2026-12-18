using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core.Tests.Support;

/// <summary>An <see cref="IUserPrompt"/> that answers with a fixed choice and records each question: the files it names, joined.</summary>
internal sealed class FakePrompt(bool discard) : IUserPrompt
{
    public List<string> Asked { get; } = [];

    public bool Discard { get; set; } = discard;

    // The files each reload question named.
    public List<string> ReloadAsked { get; } = [];

    public bool Reload { get; set; }

    // When set, each reload question waits for this task's answer instead of Reload, so a test can act while it is shown.
    public TaskCompletionSource<bool>? ReloadGate { get; set; }

    public Task<bool> ConfirmDiscardChangesAsync(IReadOnlyList<string> fileNames, CancellationToken cancellationToken)
    {
        Asked.Add(string.Join(", ", fileNames));
        return Task.FromResult(Discard);
    }

    public Task<bool> ConfirmReloadAsync(string fileName, CancellationToken cancellationToken)
    {
        ReloadAsked.Add(fileName);
        return ReloadGate?.Task ?? Task.FromResult(Reload);
    }
}

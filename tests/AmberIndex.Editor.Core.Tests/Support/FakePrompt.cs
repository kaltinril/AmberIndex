using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core.Tests.Support;

/// <summary>An <see cref="IUserPrompt"/> that answers with a fixed choice and records each question.</summary>
internal sealed class FakePrompt(bool discard) : IUserPrompt
{
    public List<string> Asked { get; } = [];

    public bool Discard { get; set; } = discard;

    public Task<bool> ConfirmDiscardChangesAsync(string fileName, CancellationToken cancellationToken)
    {
        Asked.Add(fileName);
        return Task.FromResult(Discard);
    }
}

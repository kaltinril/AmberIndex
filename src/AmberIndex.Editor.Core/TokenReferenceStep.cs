namespace AmberIndex.Editor.Core;

/// <summary>One step of the alias chain from a token to its final value (<see cref="TokenDetails.Uses"/>).</summary>
public sealed class TokenReferenceStep
{
    internal TokenReferenceStep(string path, string? value, string? alias, bool exists)
    {
        Path = path;
        Value = value;
        Alias = alias;
        Exists = exists;
    }

    /// <summary>Gets the dot path the previous step's alias names, to navigate to with <see cref="EditorViewModel.Select(string)"/>.</summary>
    public string Path { get; }

    /// <summary>
    /// Gets the token's resolved value, shown as <see cref="TokenDetails.Value"/> shows it; null when no token has the
    /// path or it has no value.
    /// </summary>
    public string? Value { get; }

    /// <summary>Gets the alias this token's <c>$value</c> is written as, which the next step follows; null at the final value.</summary>
    public string? Alias { get; }

    /// <summary>Gets whether a token has the path; the chain ends at a step that names no token (or a group).</summary>
    public bool Exists { get; }
}

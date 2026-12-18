using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <summary>
/// What a rename or move would do, worked out before it is applied (<see cref="EditorViewModel.PreviewRename"/>,
/// <see cref="EditorViewModel.PreviewMove"/>): the library's refusal, or the references it rewrites.
/// </summary>
public sealed class RelocationPreview
{
    internal RelocationPreview(TokenError? error, IReadOnlyList<ReferenceRewrite> rewrites)
    {
        Error = error;
        Rewrites = rewrites;
    }

    /// <summary>Gets why the library refuses the edit, or <see langword="null"/> when it applies.</summary>
    public TokenError? Error { get; }

    /// <summary>
    /// Gets every alias, <c>$ref</c> pointer and <c>$extends</c> the edit rewrites outside the item and what it holds, in
    /// stack order (the base first) and file order; empty when it rewrites none or is refused.
    /// </summary>
    public IReadOnlyList<ReferenceRewrite> Rewrites { get; }
}

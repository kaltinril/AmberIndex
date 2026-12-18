namespace AmberIndex.Editor;

using AmberIndex.Editor.Core;

/// <summary>One reference a rename or move rewrites, as the prompt's card lists it (<see cref="ReferenceRewrite"/>).</summary>
public sealed class RewriteRow
{
    internal RewriteRow(ReferenceRewrite rewrite, bool inStack)
    {
        Path = rewrite.Path.Length == 0 ? "(top level)" : rewrite.Path;
        Member = rewrite.Member;
        FileName = inStack ? rewrite.Layer.FileName : null;
        OldText = rewrite.OldExcerpt;
        NewText = rewrite.NewExcerpt;
    }

    /// <summary>Gets the path of the token or group holding the reference.</summary>
    public string Path { get; }

    /// <summary>Gets the member rewritten, such as <c>$value</c> or <c>$extends</c>.</summary>
    public string Member { get; }

    /// <summary>Gets the file of the layer it is in, in a stack; <see langword="null"/> with one file open.</summary>
    public string? FileName { get; }

    /// <summary>Gets whether the row names its file.</summary>
    public bool HasFileName => FileName is not null;

    /// <summary>Gets what the file writes now, such as <c>"{Enemy.Speed}"</c>.</summary>
    public string OldText { get; }

    /// <summary>Gets what the edit writes instead.</summary>
    public string NewText { get; }

    /// <summary>Gets what a screen reader says for the row.</summary>
    public string AccessibleName => Path + ", " + Member + (FileName is null ? string.Empty : ", in " + FileName) + ", " + OldText + " becomes " + NewText;
}

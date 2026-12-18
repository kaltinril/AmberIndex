namespace AmberIndex.Editor.Core;

/// <summary>
/// A reference a rename or move rewrites (<see cref="RelocationPreview"/>): one member of a token or group outside the
/// item being renamed or moved, in one layer, as written before and after the edit.
/// </summary>
public sealed class ReferenceRewrite
{
    internal ReferenceRewrite(EditorLayer layer, string path, string member, string oldText, string newText)
    {
        Layer = layer;
        Path = path;
        Member = member;
        OldText = oldText;
        NewText = newText;
        (OldExcerpt, NewExcerpt) = JsonStrings.ChangedParts(oldText, newText);
    }

    /// <summary>Gets the layer whose file the rewrite changes.</summary>
    public EditorLayer Layer { get; }

    /// <summary>Gets the dot path of the token or group that holds the reference; the empty string for the root group.</summary>
    public string Path { get; }

    /// <summary>Gets the member rewritten, such as <c>$value</c> or <c>$extends</c>.</summary>
    public string Member { get; }

    /// <summary>Gets the member's value as the file writes it now.</summary>
    public string OldText { get; }

    /// <summary>Gets the member's value as the edit writes it.</summary>
    public string NewText { get; }

    /// <summary>
    /// Gets the part of <see cref="OldText"/> the edit changes, widened to whole JSON strings, such as
    /// <c>"{Enemy.Speed}"</c> inside a composite value.
    /// </summary>
    public string OldExcerpt { get; }

    /// <summary>Gets what <see cref="OldExcerpt"/> becomes, such as <c>"{Enemy.Pace}"</c>.</summary>
    public string NewExcerpt { get; }
}

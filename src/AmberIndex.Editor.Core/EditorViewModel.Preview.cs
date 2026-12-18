using System;
using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <content>
/// The rename and move preview (T19.6.3): the references the library's own rename or move rewrites, found by running it on
/// copies of the layers, so the user sees them before anything changes.
/// </content>
public sealed partial class EditorViewModel
{
    /// <summary>
    /// Returns what <see cref="Rename(string, string)"/> would do to the token or group at <paramref name="path"/>: the
    /// library's refusal, or every reference outside it that <see cref="TokenSet.Rename"/> rewrites, in any layer. Nothing
    /// changes: the rename runs on copies of the layers, so the list is exactly what the real rename writes.
    /// </summary>
    /// <param name="path">The dot path of the token or group.</param>
    /// <param name="newName">The new name.</param>
    /// <returns>The preview.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="newName"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    /// <remarks>
    /// The references inside the item itself are rewritten too, and move with it, so they are not listed. The copies are
    /// made from the layers' current text on each call; nothing is kept between calls.
    /// </remarks>
    public RelocationPreview PreviewRename(string path, string newName)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(newName);
        return Preview(path, set => set.Rename(path, newName));
    }

    /// <summary>
    /// Returns what moving the token or group at <paramref name="path"/> into another group would do, as
    /// <see cref="PreviewRename"/> does for a rename, through <see cref="TokenSet.Move"/>.
    /// </summary>
    /// <param name="path">The dot path of the token or group.</param>
    /// <param name="newParentPath">The dot path of the group it moves into; the empty string for the top level.</param>
    /// <returns>The preview.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="newParentPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public RelocationPreview PreviewMove(string path, string newParentPath)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(newParentPath);
        return Preview(path, set => set.Move(path, newParentPath));
    }

    private RelocationPreview Preview(string oldPath, Func<TokenSet, TokenEditResult> edit)
    {
        OpenDocument();
        var before = layers.ConvertAll(layer => layer.CurrentBytes());
        var copies = new TokenDocument[layers.Count];
        var versions = new int[layers.Count];
        var set = new TokenSet();
        for (var i = 0; i < copies.Length; i++)
        {
            copies[i] = TokenDocument.Load(before[i], new TokenLoadOptions { MaxFileSize = MaxFileSize });
            versions[i] = copies[i].Version;
            set.AddLayer(copies[i]);
        }

        if (edit(set).Error is { } error)
        {
            return new RelocationPreview(error, []);
        }

        var rewrites = new List<ReferenceRewrite>();
        for (var i = 0; i < copies.Length; i++)
        {
            // A layer the edit left alone keeps its version, and so its text.
            if (copies[i].Version != versions[i])
            {
                RewriteFinder.Find(rewrites, layers[i], before[i], copies[i].ToUtf8Bytes(), oldPath);
            }
        }

        return new RelocationPreview(null, rewrites);
    }
}

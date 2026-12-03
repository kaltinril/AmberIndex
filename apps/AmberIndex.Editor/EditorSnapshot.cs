namespace AmberIndex.Editor;

using System.IO;

/// <summary>
/// A scripted, off-screen run of the editor: after the startup file opens (or a new file starts; with neither, at once, on
/// the empty start), apply these steps through the editor's own handlers, draw the result into a render target and write
/// it as PNG. Used to check the UI without showing a window.
/// </summary>
public sealed class EditorSnapshot
{
    /// <param name="output">Where the PNG is written.</param>
    public EditorSnapshot(Stream output) => Output = output;

    /// <summary>Gets where the PNG is written.</summary>
    public Stream Output { get; }

    /// <summary>Gets whether to start a new file, as the New button does, instead of opening one.</summary>
    public bool New { get; init; }

    /// <summary>Gets the token or group path to select, if any.</summary>
    public string? Select { get; init; }

    /// <summary>Gets the index of the problem to jump to, as a click on the errors pane does, if any.</summary>
    public int? JumpToError { get; init; }

    /// <summary>Gets the text to type into the value box and apply, if any.</summary>
    public string? EditValue { get; init; }

    /// <summary>Gets the name of a group to add, as the Add group button does, after the value edit, if any.</summary>
    public string? AddGroup { get; init; }

    /// <summary>
    /// Gets the name of a token to add, as the Add token button does, after the group is added, with
    /// <see cref="TokenType"/>, <see cref="TokenValue"/> and <see cref="TokenDescription"/>, if any.
    /// </summary>
    public string? AddToken { get; init; }

    /// <summary>Gets the type typed into the add form for <see cref="AddToken"/>, if any.</summary>
    public string? TokenType { get; init; }

    /// <summary>Gets the value typed into the add form for <see cref="AddToken"/>, if any.</summary>
    public string? TokenValue { get; init; }

    /// <summary>Gets the description typed into the add form for <see cref="AddToken"/>, if any.</summary>
    public string? TokenDescription { get; init; }

    /// <summary>Gets the new name for the selection, as the Rename button applies it, after the adds, if any.</summary>
    public string? Rename { get; init; }

    /// <summary>Gets whether to delete the selection, as the Delete button does, after the rename.</summary>
    public bool Delete { get; init; }

    /// <summary>
    /// Gets whether to save as, as the Save as button does, after the edits; the head answers the save dialog with the
    /// path it was given.
    /// </summary>
    public bool SaveAs { get; init; }

    /// <summary>Gets whether to save, as the Save button does, after the other steps.</summary>
    public bool Save { get; init; }
}

namespace AmberIndex.Editor.Core;

/// <summary>What a change to an open file made outside the editor did (<see cref="EditorViewModel.ApplyExternalChangeAsync"/>).</summary>
public enum ExternalChange
{
    /// <summary>
    /// Nothing: the file holds what the editor last read or wrote, what it shows, or what the user chose to keep; or content
    /// that does not load as a token file (a save caught midway), which waits for the next change.
    /// </summary>
    None,

    /// <summary>The layer was reloaded with the file's content.</summary>
    Reloaded,

    /// <summary>The user kept the editor's version; the layer stays unsaved, and this content is not asked about again.</summary>
    KeptMine,

    /// <summary>The file is gone (deleted, or renamed away); the layer stays open, unsaved, so a save writes it back.</summary>
    Missing,

    /// <summary>The layer's question is still shown, or a file command is running: tell it again later.</summary>
    Busy,
}

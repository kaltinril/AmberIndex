using System;
using System.ComponentModel;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <summary>
/// One open file of the editor's stack (<see cref="EditorViewModel.Layers"/>): its document, its name, and whether it has
/// unsaved changes of its own.
/// </summary>
public sealed class EditorLayer : INotifyPropertyChanged
{
    private int savedVersion;
    private byte[] savedBytes;
    private byte[]? lastOnDisk;
    private int versionBeforeMissing;
    private int dirtyCheckedVersion = -1;
    private bool dirtyChecked;
    private bool reportedDirty;
    private bool isActive;
    private byte[]? bytes;
    private int bytesVersion = -1;
    private JsonDocument? written;
    private int writtenVersion = -1;

    internal EditorLayer(TokenDocument document, string fileName, object? file, bool isUntitled)
    {
        Document = document;
        FileName = fileName;
        File = file;
        IsUntitled = isUntitled;
        savedVersion = document.Version;
        savedBytes = CurrentBytes();
        HistoryVersion = document.Version;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the layer's document, with every applied edit.</summary>
    public TokenDocument Document { get; }

    /// <summary>Gets the file's name, or <c>untitled.tokens.json</c> for a new one until its first save.</summary>
    public string FileName { get; private set; }

    /// <summary>Gets whether the layer is a new file that has never been saved, so saving it asks where.</summary>
    public bool IsUntitled { get; private set; }

    /// <summary>Gets whether this is the layer adds write into (<see cref="EditorViewModel.ActiveLayer"/>).</summary>
    public bool IsActive
    {
        get => isActive;
        internal set
        {
            if (isActive != value)
            {
                isActive = value;
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    /// <summary>
    /// Gets whether the document has edits that are not saved: its bytes differ from those it was opened with or last saved
    /// as, so undoing or editing back to the saved text makes it clean again.
    /// </summary>
    public bool IsDirty
    {
        get
        {
            if (Document.Version == savedVersion)
            {
                return false;
            }

            // Compared once per version: the text changes only with a new version.
            if (Document.Version != dirtyCheckedVersion)
            {
                dirtyCheckedVersion = Document.Version;
                dirtyChecked = !CurrentBytes().AsSpan().SequenceEqual(savedBytes);
            }

            return dirtyChecked;
        }
    }

    // What identifies the file to the head (OpenedFile.File); null when the head gave nothing, or the layer is untitled.
    internal object? File { get; private set; }

    // The version the undo history's steps lead to; another one means the document was changed outside the view model.
    internal int HistoryVersion { get; set; }

    // The document's bytes at its current version, copied once per version: an edit, its undo record and the unsaved
    // check all read the same text. The array is never written to.
    internal byte[] CurrentBytes()
    {
        if (Document.Version != bytesVersion || bytes is null)
        {
            bytes = Document.ToUtf8Bytes();
            bytesVersion = Document.Version;
        }

        return bytes;
    }

    // The object the layer writes at a path, from one parse of its text per version: selecting, typing in the alias picker
    // and reading the own type never parse the file again until it changes.
    internal bool TryGetWritten(string path, out JsonElement element)
    {
        if (writtenVersion != Document.Version)
        {
            written?.Dispose();
            written = WrittenJson.Parse(CurrentBytes());
            writtenVersion = Document.Version;
        }

        element = default;
        return written is not null && WrittenJson.TryFind(written.RootElement, path, out element);
    }

    internal void MarkSaved(int version, byte[] content)
    {
        savedVersion = version;
        savedBytes = content;
        lastOnDisk = null;
        dirtyCheckedVersion = -1;
        WriteFailed = false;
    }

    // Whether the editor's last save of the layer failed part way through writing its file (a PartlyWrittenException), so
    // the file may hold part of that write: a change to it is then asked about, never reloaded without asking.
    internal bool WriteFailed { get; private set; }

    internal void MarkWriteFailed() => WriteFailed = true;

    // What the file holds as far as the editor knows: the bytes it was opened with, last saved as, reloaded from or kept
    // over; empty while the file is gone (IsMissing).
    internal byte[] SavedBytes => savedBytes;

    // Whether the file was deleted or renamed away outside the editor since it was last read or written.
    internal bool IsMissing => lastOnDisk is not null;

    // Whether reloading would lose edits: the text differs from what the file last held, before it went missing too.
    internal bool HasEditsSinceDisk => IsMissing ? !CurrentBytes().AsSpan().SequenceEqual(lastOnDisk) : IsDirty;

    // The file now holds content, written outside the editor or kept over by the user: the layer is unsaved while its text
    // differs from it.
    internal void MarkOnDisk(byte[] content)
    {
        savedBytes = content;
        savedVersion = CurrentBytes().AsSpan().SequenceEqual(content) ? Document.Version : -1;
        lastOnDisk = null;
        dirtyCheckedVersion = -1;
        WriteFailed = false;
    }

    // The file is gone: the layer stays unsaved, whatever its text, until it is written again or the file comes back.
    internal void MarkMissing()
    {
        if (lastOnDisk is null)
        {
            lastOnDisk = savedBytes;
            versionBeforeMissing = savedVersion;
        }

        savedBytes = [];
        savedVersion = -1;
        dirtyCheckedVersion = -1;
    }

    // Whether the file came back holding what it held before it went missing.
    internal bool CameBackUnchanged(byte[] content) => lastOnDisk is not null && lastOnDisk.AsSpan().SequenceEqual(content);

    // The file is back as it was: the saved state is the one it had before the file went missing.
    internal void MarkBack()
    {
        savedBytes = lastOnDisk ?? savedBytes;
        savedVersion = versionBeforeMissing;
        lastOnDisk = null;
        dirtyCheckedVersion = -1;
    }

    internal void MarkSavedAs(SavedFile saved)
    {
        File = saved.File;
        if (FileName != saved.Name)
        {
            FileName = saved.Name;
            OnPropertyChanged(nameof(FileName));
        }

        if (IsUntitled)
        {
            IsUntitled = false;
            OnPropertyChanged(nameof(IsUntitled));
        }
    }

    internal void RaiseIfDirtyChanged()
    {
        if (reportedDirty != IsDirty)
        {
            reportedDirty = IsDirty;
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    private void OnPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

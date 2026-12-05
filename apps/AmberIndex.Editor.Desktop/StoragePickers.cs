namespace AmberIndex.Editor.Desktop;

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

/// <summary>
/// The system's open and save dialogs through Avalonia's storage provider, answering with a local path, which the
/// editor core reads and saves in place.
/// </summary>
internal static class StoragePickers
{
    private static readonly FilePickerFileType TokenFiles = new("Token files")
    {
        Patterns = ["*.tokens.json", "*.tokens", "*.json"],
        MimeTypes = ["application/json", "application/design-tokens+json"],
        AppleUniformTypeIdentifiers = ["public.json"],
    };

    public static async Task<string?> ChooseOpenPathAsync(TopLevel topLevel, CancellationToken cancellationToken, string? startFolder = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a token file",
            AllowMultiple = false,
            FileTypeFilter = [TokenFiles, FilePickerFileTypes.All],
            SuggestedStartLocation = await FolderAsync(topLevel, startFolder).ConfigureAwait(true),
        }).ConfigureAwait(true);
        return files.Count == 0 ? null : LocalPath(files[0]);
    }

    public static async Task<string?> ChooseSavePathAsync(TopLevel topLevel, string suggestedName, CancellationToken cancellationToken, string? startFolder = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the token file as",
            SuggestedStartLocation = await FolderAsync(topLevel, startFolder).ConfigureAwait(true),
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = [TokenFiles],
            ShowOverwritePrompt = true,
        }).ConfigureAwait(true);
        return file is null ? null : LocalPath(file);
    }

    // The folder the last file came from or went to (EditorSettings.LastDirectory), if it still exists; otherwise the
    // system picks.
    private static async Task<IStorageFolder?> FolderAsync(TopLevel topLevel, string? path) =>
        string.IsNullOrEmpty(path) ? null : await topLevel.StorageProvider.TryGetFolderFromPathAsync(path).ConfigureAwait(true);

    // Every desktop picker answers with a file on disk; one that does not (a sandboxed portal's document) is reported as
    // a file the editor cannot use, which the view shows instead of opening or saving.
    private static string LocalPath(IStorageItem item) =>
        item.TryGetLocalPath() ?? throw new NotSupportedException("The chosen file has no local path the editor can read and save in place.");
}

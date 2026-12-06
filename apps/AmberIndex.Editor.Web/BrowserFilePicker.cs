namespace AmberIndex.Editor.Web;

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

/// <summary>
/// The browser's file picker, handles and download for <see cref="PickerFileAccess"/>. Where the browser has the File
/// System Access pickers (Chromium), open and save as go through Avalonia's storage provider, which gives a handle the
/// editor writes back to. Elsewhere (Firefox, Safari) open reads through a file input (<c>files.js</c>) and every save
/// downloads.
/// </summary>
/// <remarks>
/// Without the native pickers Avalonia's storage provider falls back to the native-file-system-adapter polyfill, whose
/// file input (in the build Avalonia 12.1 pins) never answers a cancelled dialog, which would leave the editor's open
/// waiting forever; <c>files.js</c> answers the input's <c>cancel</c> event instead. Every JavaScript failure becomes an
/// <see cref="IOException"/>, which the view reports as a file that could not be opened or saved.
/// </remarks>
/// <param name="topLevel">The view's top level, whose storage provider shows the native pickers.</param>
internal sealed class BrowserFilePicker(Func<TopLevel?> topLevel) : IFilePicker
{
    private const string InputAccept = ".json,.tokens,application/json";

    private static readonly FilePickerFileType TokenFiles = new("Token files")
    {
        Patterns = ["*.json", "*.tokens"],
        MimeTypes = ["application/json"],
    };

    public bool CanChooseSaveTarget => BrowserFiles.HasFileSystemAccess();

    private IStorageProvider StorageProvider =>
        (topLevel() ?? throw new InvalidOperationException("The editor's view is not shown.")).StorageProvider;

    public async Task<PickedFile?> OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return BrowserFiles.HasFileSystemAccess()
                ? await OpenThroughStorageProviderAsync(cancellationToken).ConfigureAwait(true)
                : await OpenThroughInputAsync().ConfigureAwait(true);
        }
        catch (JSException exception)
        {
            throw new IOException(exception.Message, exception);
        }
    }

    public async Task<IWritableFile?> ChooseSaveTargetAsync(string suggestedName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save the token file as",
                SuggestedFileName = suggestedName,
                DefaultExtension = "json",
                FileTypeChoices = [TokenFiles],
                ShowOverwritePrompt = true,
            }).ConfigureAwait(true);
            return file is null ? null : new HandleFile(file);
        }
        catch (JSException exception)
        {
            throw new IOException(exception.Message, exception);
        }
    }

    public void Download(string name, ReadOnlySpan<byte> content)
    {
        try
        {
            // files.js copies the bytes out before it returns and never writes to them.
            BrowserFiles.Download(name, MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(content), content.Length));
        }
        catch (JSException exception)
        {
            throw new IOException(exception.Message, exception);
        }
    }

    private static async Task<PickedFile?> OpenThroughInputAsync()
    {
        using var picked = await BrowserFiles.PickFileAsync(InputAccept, EditorViewModel.MaxFileSize).ConfigureAwait(true);
        if (picked is null)
        {
            return null;
        }

        var name = picked.GetPropertyAsString("name") ?? string.Empty;
        return picked.GetPropertyAsBoolean("tooLarge")
            ? throw new IOException(PickedFileReader.TooLargeMessage(name))
            : new PickedFile(name, picked.GetPropertyAsByteArray("bytes") ?? [], Writable: null);
    }

    private async Task<PickedFile?> OpenThroughStorageProviderAsync(CancellationToken cancellationToken)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a token file",
            AllowMultiple = false,
            FileTypeFilter = [TokenFiles, FilePickerFileTypes.All],
        }).ConfigureAwait(true);
        if (files.Count == 0)
        {
            return null;
        }

        var file = files[0];
        var properties = await file.GetBasicPropertiesAsync().ConfigureAwait(true);
        var content = await PickedFileReader.ReadAsync(properties.Size, file.OpenReadAsync, EditorViewModel.MaxFileSize, cancellationToken).ConfigureAwait(true)
            ?? throw new IOException(PickedFileReader.TooLargeMessage(file.Name));
        return new PickedFile(file.Name, content, new HandleFile(file));
    }

    /// <summary>A file picked through the File System Access API, written back through its handle.</summary>
    private sealed class HandleFile(IStorageFile file) : IWritableFile
    {
        public string Name => file.Name;

        public async Task WriteAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
        {
            try
            {
                // The browser writes into a copy and replaces the file only when the stream is closed, so a failed write
                // leaves the stream unclosed and the file as it was: closing it would commit the partial copy.
                var stream = await file.OpenWriteAsync().ConfigureAwait(true);
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(true);
                await stream.DisposeAsync().ConfigureAwait(true);
            }
            catch (JSException exception)
            {
                throw new IOException(exception.Message, exception);
            }
        }
    }
}

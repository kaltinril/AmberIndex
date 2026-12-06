namespace AmberIndex.Editor;

using System;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// The platform half of <see cref="PickerFileAccess"/>, for a head with no file system of its own (the browser): the
/// system's file picker, a writable handle to a picked file where the platform gives one, and a download.
/// </summary>
internal interface IFilePicker
{
    /// <summary>Gets whether <see cref="ChooseSaveTargetAsync"/> can ask the user for a file to write.</summary>
    bool CanChooseSaveTarget { get; }

    /// <summary>Asks the user for a file and reads it.</summary>
    /// <returns>The file, or <see langword="null"/> when the user cancels.</returns>
    Task<PickedFile?> OpenAsync(CancellationToken cancellationToken);

    /// <summary>Asks the user for a file to write, offering a name; only called when <see cref="CanChooseSaveTarget"/>.</summary>
    /// <returns>The file, or <see langword="null"/> when the user cancels.</returns>
    Task<IWritableFile?> ChooseSaveTargetAsync(string suggestedName, CancellationToken cancellationToken);

    /// <summary>Offers the bytes to the user as a downloaded file with the given name.</summary>
    void Download(string name, ReadOnlySpan<byte> content);
}

/// <summary>A file the platform lets the editor write again, such as a browser's file system handle.</summary>
internal interface IWritableFile
{
    /// <summary>Gets the file's name, to show the user.</summary>
    string Name { get; }

    /// <summary>Replaces the file's content with exactly these bytes.</summary>
    Task WriteAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
}

/// <summary>A file the user picked: its name, its exact bytes and, where the platform allows, a way to write it back.</summary>
/// <param name="Name">The name to show the user.</param>
/// <param name="Content">The file's bytes, exactly as stored.</param>
/// <param name="Writable">The file to write back to, or <see langword="null"/> when the platform gives no such handle.</param>
internal sealed record PickedFile(string Name, ReadOnlyMemory<byte> Content, IWritableFile? Writable);

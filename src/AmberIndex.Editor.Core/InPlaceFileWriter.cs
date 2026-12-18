using System;
using System.IO;
using System.Security.AccessControl;

namespace AmberIndex.Editor.Core;

/// <summary>
/// Saves a token file by writing its new bytes into the existing file, or creating it for a save as to a new name, for
/// heads that save to a file system.
/// </summary>
/// <remarks>
/// Token files are shared with other tools and people, so a save changes the bytes and nothing else: the file keeps its
/// attributes, permissions, owner and ACLs, a hard link to it sees the new bytes, and a symbolic link it is reached
/// through stays a link to the updated target. Writing a new file and moving it over the original would lose all of
/// those. A hidden copy of the original, no more open than the original, is kept beside it while the bytes are written, so
/// a failed write can be recovered.
/// </remarks>
internal static class InPlaceFileWriter
{
    /// <summary>Writes <paramref name="content"/> into the existing file at <paramref name="path"/>, replacing its bytes.</summary>
    /// <param name="path">The file to save; it must exist.</param>
    /// <param name="content">The bytes the file holds afterwards, exactly.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist; nothing is created.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The file cannot be written (read-only, or no permission), or no backup can be created beside it; it is unchanged
    /// and no other file is left.
    /// </exception>
    /// <exception cref="IOException">
    /// The file could not be opened (for example another program holds it open for writing) or backed up, in which case it
    /// is unchanged and no other file is left; or the write failed part way, a <see cref="PartlyWrittenException"/>, whose
    /// message names the backup that holds the file's previous bytes, which is left beside it.
    /// </exception>
    public static void Write(string path, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(path);
        var full = Path.GetFullPath(path);

        // Opened before the backup exists, so a file that cannot be written fails here with nothing created. Opening for
        // writing does not truncate, and the backup's read shares this handle's file.
        var stream = new FileStream(full, FileMode.Open, FileAccess.Write, FileShare.Read);
        string backup;
        try
        {
            backup = CreateBackup(full);
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        try
        {
            using (stream)
            {
                stream.Write(content);
                stream.SetLength(content.Length);
                stream.Flush(flushToDisk: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new PartlyWrittenException($"Could not save '{full}': {exception.Message} Its previous content is kept in '{backup}'.", exception);
        }

        Delete(backup);
    }

    /// <summary>Creates a new file at <paramref name="path"/> holding exactly <paramref name="content"/>, for a save as.</summary>
    /// <param name="path">The file to create; it must not exist.</param>
    /// <param name="content">The bytes the file holds afterwards, exactly.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be written; nothing is created.</exception>
    /// <exception cref="IOException">
    /// A file already exists at the path, which is left unchanged; or the write failed part way, in which case the new file
    /// is removed.
    /// </exception>
    public static void Create(string path, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(path);
        var full = Path.GetFullPath(path);

        // CreateNew never opens an existing file, so a file that appeared since the user chose the name is not replaced
        // without the in-place write's backup.
        var stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Only the file this call created is removed.
            Delete(full);
            throw;
        }
    }

    /// <summary>
    /// Copies the file beside itself as a hidden file (a leading dot, and the Hidden attribute on Windows) and returns the
    /// copy's path. The copy is created with the original's access rules (Windows) or mode (elsewhere), so a protected
    /// file's previous bytes are never readable by more people than the file itself, even for a moment.
    /// </summary>
    internal static string CreateBackup(string full)
    {
        var backup = Path.Combine(Path.GetDirectoryName(full) ?? string.Empty, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N")[..8] + ".backup");

        // Opening the path follows a symbolic link, so the backup holds the target's bytes.
        using var input = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var output = CreateLike(full, backup);
        try
        {
            using (output)
            {
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }

            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(backup, File.GetAttributes(backup) | FileAttributes.Hidden);
            }
        }
        catch
        {
            // Only a copy this call created is removed (CreateNew never opens an existing file).
            Delete(backup);
            throw;
        }

        return backup;
    }

    private static FileStream CreateLike(string original, string backup)
    {
        if (OperatingSystem.IsWindows())
        {
            // Only the access rules: the owner stays the account saving, which needs no extra privilege.
            var security = new FileInfo(original).GetAccessControl(AccessControlSections.Access);
            return new FileInfo(backup).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, security);
        }

        return new FileStream(backup, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = File.GetUnixFileMode(original),
        });
    }

    private static void Delete(string file)
    {
        try
        {
            // A backup keeps the original's read-only attribute, which would refuse the delete on Windows.
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The save itself is decided; a backup or a part-written new file that cannot be removed is left.
        }
    }

    /// <summary>
    /// A save that failed after it began writing into the file it saves (<see cref="Write"/>): the file may hold part of the
    /// new bytes, and the message names the backup that holds its previous ones.
    /// </summary>
    internal sealed class PartlyWrittenException(string message, Exception innerException) : IOException(message, innerException);
}

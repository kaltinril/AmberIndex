using System;
using System.IO;

namespace AmberIndex.Editor.Core;

/// <summary>Saves a token file by writing its new bytes into the existing file, for heads that save to a file system.</summary>
/// <remarks>
/// Token files are shared with other tools and people, so a save changes the bytes and nothing else: the file keeps its
/// attributes, permissions, owner and ACLs, a hard link to it sees the new bytes, and a symbolic link it is reached
/// through stays a link to the updated target. Writing a new file and moving it over the original would lose all of
/// those. A copy of the original is kept beside it while the bytes are written, so a failed write can be recovered.
/// </remarks>
public static class InPlaceFileWriter
{
    /// <summary>Writes <paramref name="content"/> into the existing file at <paramref name="path"/>, replacing its bytes.</summary>
    /// <param name="path">The file to save; it must exist.</param>
    /// <param name="content">The bytes the file holds afterwards, exactly.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist; nothing is created.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The file cannot be written (read-only, or no permission); it is unchanged and no other file is left.
    /// </exception>
    /// <exception cref="IOException">
    /// The file could not be opened (for example another program holds it open for writing), in which case it is
    /// unchanged and no other file is left; or the write failed part way, in which case the message names the backup that
    /// holds the file's previous bytes, which is left beside it.
    /// </exception>
    public static void Write(string path, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(path);
        var full = Path.GetFullPath(path);
        var backup = Path.Combine(Path.GetDirectoryName(full) ?? string.Empty, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N")[..8] + ".backup");

        // File.Copy follows a symbolic link, so the backup holds the target's bytes.
        File.Copy(full, backup);
        FileStream stream;
        try
        {
            stream = new FileStream(full, FileMode.Open, FileAccess.Write, FileShare.Read);
        }
        catch
        {
            // Nothing was written: the original is intact, so the backup is not needed.
            Delete(backup);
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
            throw new IOException($"Could not save '{full}': {exception.Message} Its previous content is kept in '{backup}'.", exception);
        }

        Delete(backup);
    }

    private static void Delete(string backup)
    {
        try
        {
            // The copy keeps a read-only attribute, which would refuse the delete on Windows.
            File.SetAttributes(backup, FileAttributes.Normal);
            File.Delete(backup);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The save itself is decided; a backup that cannot be removed is left, holding the previous bytes.
        }
    }
}

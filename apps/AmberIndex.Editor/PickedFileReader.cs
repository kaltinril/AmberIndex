namespace AmberIndex.Editor;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;

/// <summary>
/// Reads a file the browser hands the editor (picked or dropped), held to the size the editor opens: before it is read
/// when the browser reports a size, and while it is read either way, so an oversized file is never held in memory.
/// </summary>
internal static class PickedFileReader
{
    private const int BufferSize = 81920;

    /// <summary>The message for a file larger than <see cref="EditorViewModel.MaxFileSize"/>.</summary>
    public static string TooLargeMessage(string name) =>
        name + " is larger than the " + (EditorViewModel.MaxFileSize / (1024 * 1024)) + " MB the editor opens.";

    /// <summary>Reads the file whole.</summary>
    /// <param name="reportedSize">The size the platform reports, or <see langword="null"/> when it reports none.</param>
    /// <param name="open">Opens the file for reading; the stream is disposed here.</param>
    /// <param name="limit">The largest file read, <see cref="EditorViewModel.MaxFileSize"/> outside tests.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file's bytes, or <see langword="null"/> when it is larger than <paramref name="limit"/>.</returns>
    public static async Task<byte[]?> ReadAsync(ulong? reportedSize, Func<Task<Stream>> open, long limit, CancellationToken cancellationToken)
    {
        if (reportedSize > (ulong)limit)
        {
            return null;
        }

        using var content = new MemoryStream();
        await using (var stream = await open().ConfigureAwait(true))
        {
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(true)) > 0)
            {
                if (content.Length + read > limit)
                {
                    return null;
                }

                content.Write(buffer, 0, read);
            }
        }

        return content.ToArray();
    }
}

using System.IO;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// Frozen copy of the stream read that <c>Utf8Source.ReadAll</c> replaced (F14.5): a growing
/// <see cref="MemoryStream"/> filled in 16 KB chunks until a read returns zero. The oracle for
/// <see cref="StreamLoadTests"/>. Never optimize or "fix" this copy.
/// </summary>
internal static class ReferenceStreamRead
{
    public static byte[] ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}

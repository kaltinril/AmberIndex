using System;
using System.IO;

namespace AmberIndex.Internal;

/// <summary>Reads the rest of a stream into an exact-size array, the source a <see cref="TokenDocument"/> keeps.</summary>
internal static class Utf8Source
{
    // Array.MaxLength, which netstandard2.0 lacks: the largest byte array every runtime can allocate.
    private const int MaxLength = 0x7FFFFFC7;
    private const int InitialCapacity = 16384;

    // The largest remaining length trusted to size the buffer up front. A stream claiming more (a large token file, or a
    // stream that over-reports, say 10 KB claiming 1.5 GB) starts on the growing path instead, so a wrong claim can never
    // cost a huge allocation (an out-of-memory risk on browser-wasm and mobile). 64 MB is far beyond any token file seen
    // (50,000 tokens is about 3.8 MB), so a correct length below it still costs one allocation.
    private const int MaxUpFrontLength = 64 * 1024 * 1024;

    /// <summary>
    /// Reads from the stream's current position until a read returns zero, without seeking, and returns exactly the
    /// bytes read. A seekable stream's remaining length sizes the buffer, so a correct length costs one allocation of the
    /// content; a length that is wrong or refused only costs more allocation, never different bytes.
    /// </summary>
    /// <exception cref="IOException">The content is longer than the largest byte array.</exception>
    internal static byte[] ReadAll(Stream stream)
    {
        var remaining = RemainingLength(stream);
        var buffer = new byte[remaining ?? InitialCapacity];
        var length = Fill(stream, buffer, 0);
        if (length < buffer.Length)
        {
            return Trim(buffer, length);
        }

        if (remaining is not null)
        {
            // The buffer holds all the length promised; a one-byte read tells a correct length from one too short.
            var probe = new byte[1];
            if (stream.Read(probe, 0, 1) == 0)
            {
                return buffer;
            }

            buffer = Grow(buffer);
            buffer[length++] = probe[0];
        }

        while (true)
        {
            length = Fill(stream, buffer, length);
            if (length < buffer.Length)
            {
                return Trim(buffer, length);
            }

            buffer = Grow(buffer);
        }
    }

    // Null when the stream cannot say or is not trusted: not seekable, a getter that throws, or above MaxUpFrontLength.
    // Loading never needed CanSeek, Length or Position, so whatever they throw (IOException, ObjectDisposedException,
    // NotSupportedException, ...) only means the length is unknown; Read alone decides the bytes and its exceptions
    // propagate.
    private static int? RemainingLength(Stream stream)
    {
        long remaining;
        try
        {
            if (!stream.CanSeek)
            {
                return null;
            }

            remaining = stream.Length - stream.Position;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }

        return remaining <= 0 ? 0 : remaining <= MaxUpFrontLength ? (int)remaining : null;
    }

    // Reads until the buffer is full or a read returns zero; returns the new length.
    private static int Fill(Stream stream, byte[] buffer, int length)
    {
        while (length < buffer.Length)
        {
            var read = stream.Read(buffer, length, buffer.Length - length);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        return length;
    }

    private static byte[] Grow(byte[] buffer)
    {
        if (buffer.Length >= MaxLength)
        {
            throw new IOException("The stream is longer than the largest byte array.");
        }

        var grown = new byte[(int)Math.Min(Math.Max(2L * buffer.Length, InitialCapacity), MaxLength)];
        Buffer.BlockCopy(buffer, 0, grown, 0, buffer.Length);
        return grown;
    }

    private static byte[] Trim(byte[] buffer, int length)
    {
        var exact = new byte[length];
        Buffer.BlockCopy(buffer, 0, exact, 0, length);
        return exact;
    }
}

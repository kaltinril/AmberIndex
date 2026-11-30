using System;
using System.IO;

namespace AmberIndex.Tests.Support;

/// <summary>
/// A read-only, forward-only stream like a web response or a <c>TitleContainer</c> stream: every seek,
/// length or position call throws, and each read returns at most <c>maxChunk</c> bytes, so a loader that
/// assumes one read fills its buffer, or that seeks, fails.
/// </summary>
internal sealed class NonSeekableStream : Stream
{
    private readonly byte[] content;
    private readonly int maxChunk;
    private int position;

    public NonSeekableStream(byte[] content, int maxChunk)
    {
        this.content = content;
        this.maxChunk = maxChunk;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException("Length on a non-seekable stream.");

    public override long Position
    {
        get => throw new NotSupportedException("Position on a non-seekable stream.");
        set => throw new NotSupportedException("Position on a non-seekable stream.");
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = Math.Min(Math.Min(count, maxChunk), content.Length - position);
        Array.Copy(content, position, buffer, offset, n);
        position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("Seek on a non-seekable stream.");

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}

/// <summary>A write-only stream: <see cref="CanRead"/> is false.</summary>
internal sealed class WriteOnlyStream : Stream
{
    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Read on a write-only stream.");

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count)
    {
    }

    public override void Flush()
    {
    }
}

/// <summary>A readable stream whose every read throws <see cref="IOException"/>.</summary>
internal sealed class FailingStream : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Simulated read failure.");

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}

/// <summary>
/// A read-only stream that says it can seek but may report a wrong <see cref="Length"/> (off by
/// <c>lengthError</c> bytes from the real content), may throw <see cref="NotSupportedException"/> from
/// <see cref="Length"/> or <see cref="Position"/> anyway (or the exception <c>getterFailure</c> makes), and returns at most <c>maxChunk</c> bytes per read. Reads
/// always deliver exactly the real content from the current position, whatever the length says.
/// </summary>
internal sealed class SeekableTestStream : Stream
{
    private readonly byte[] content;
    private readonly long lengthError;
    private readonly int maxChunk;
    private readonly bool lengthThrows;
    private readonly bool positionThrows;
    private readonly Func<string, Exception> getterFailure;
    private long position;

    public SeekableTestStream(
        byte[] content,
        long lengthError = 0,
        int maxChunk = int.MaxValue,
        bool lengthThrows = false,
        bool positionThrows = false,
        Func<string, Exception>? getterFailure = null)
    {
        this.content = content;
        this.lengthError = lengthError;
        this.maxChunk = maxChunk;
        this.lengthThrows = lengthThrows;
        this.positionThrows = positionThrows;
        this.getterFailure = getterFailure ?? (message => new NotSupportedException(message));
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => lengthThrows ? throw getterFailure("Length on this stream.") : content.Length + lengthError;

    public override long Position
    {
        get => positionThrows ? throw getterFailure("Position on this stream.") : position;
        set => position = value;
    }

    /// <summary>Gets the real read position, which the <see cref="Position"/> property may refuse to report.</summary>
    public long RealPosition => position;

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = (int)Math.Max(0, Math.Min(Math.Min(count, maxChunk), content.Length - position));
        Array.Copy(content, position, buffer, offset, n);
        position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The loader must not seek.");

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}

/// <summary>
/// A seekable stream over a file that is still being written, the hot-reload case: <see cref="Length"/> reports only the
/// bytes visible so far, and every read first makes <c>revealPerRead</c> more bytes visible, until the whole content is.
/// </summary>
internal sealed class GrowingStream : Stream
{
    private readonly byte[] content;
    private readonly int revealPerRead;
    private int visible;
    private int position;

    public GrowingStream(byte[] content, int initiallyVisible, int revealPerRead)
    {
        this.content = content;
        this.revealPerRead = revealPerRead;
        visible = Math.Min(initiallyVisible, content.Length);
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => visible;

    public override long Position
    {
        get => position;
        set => throw new NotSupportedException("The loader must not seek.");
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        visible = (int)Math.Min(content.Length, (long)visible + revealPerRead);
        var n = Math.Min(count, visible - position);
        Array.Copy(content, position, buffer, offset, n);
        position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The loader must not seek.");

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}

/// <summary>
/// A stream whose reads return zero once at <c>pauseAt</c> and then deliver the rest of the content, like a source that
/// reports an end and later has more. A reader must stop at the first zero.
/// </summary>
internal sealed class PausingStream : Stream
{
    private readonly byte[] content;
    private readonly int pauseAt;
    private readonly bool canSeek;
    private bool paused;
    private int position;

    public PausingStream(byte[] content, int pauseAt, bool canSeek)
    {
        this.content = content;
        this.pauseAt = pauseAt;
        this.canSeek = canSeek;
    }

    public override bool CanRead => true;

    public override bool CanSeek => canSeek;

    public override bool CanWrite => false;

    public override long Length => canSeek ? content.Length : throw new NotSupportedException("Length on a non-seekable stream.");

    public override long Position
    {
        get => canSeek ? position : throw new NotSupportedException("Position on a non-seekable stream.");
        set => throw new NotSupportedException("The loader must not seek.");
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (position == pauseAt && !paused)
        {
            paused = true;
            return 0;
        }

        var end = paused ? content.Length : pauseAt;
        var n = Math.Min(count, end - position);
        Array.Copy(content, position, buffer, offset, n);
        position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The loader must not seek.");

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}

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

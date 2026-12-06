using System;
using System.IO;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// <see cref="PickedFileReader"/>: a file the browser hands the editor is held to the size the editor opens before it is
/// read when its size is known, and while it is read either way.
/// </summary>
public sealed class PickedFileReaderTests
{
    private static System.Threading.CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_within_the_limit_is_read_whole()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };

        var read = await PickedFileReader.ReadAsync(4, () => Task.FromResult<Stream>(new MemoryStream(bytes)), limit: 4, Cancel);

        read.ShouldBe(bytes);
    }

    [Fact]
    public async Task A_reported_size_past_the_limit_is_refused_without_opening_the_file()
    {
        var opened = false;

        var read = await PickedFileReader.ReadAsync(5, () =>
        {
            opened = true;
            return Task.FromResult<Stream>(new MemoryStream(new byte[5]));
        }, limit: 4, Cancel);

        read.ShouldBeNull();
        opened.ShouldBeFalse();
    }

    [Fact]
    public async Task A_stream_longer_than_the_limit_is_refused_while_read()
    {
        var stream = new EndlessStream();

        var read = await PickedFileReader.ReadAsync(null, () => Task.FromResult<Stream>(stream), limit: 1000, Cancel);

        read.ShouldBeNull();
        stream.Served.ShouldBeLessThanOrEqualTo(1000 + 81920);
    }

    [Fact]
    public void The_message_names_the_file_and_the_editor_s_limit()
    {
        PickedFileReader.TooLargeMessage("game.tokens.json").ShouldBe("game.tokens.json is larger than the 256 MB the editor opens.");
    }

    private sealed class EndlessStream : Stream
    {
        public long Served { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)' ', offset, count);
            Served += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

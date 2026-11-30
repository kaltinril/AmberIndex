using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// <c>TokenDocument.Load</c> from a stream (F14.5) sizes its buffer from a seekable stream's remaining length, yet keeps
/// exactly the bytes from the current position to the end of every stream (seekable or not, one byte per read, a
/// <c>Length</c> too short, too long or refused) and reports the errors the span route reports. The frozen
/// <see cref="ReferenceStreamRead"/> is the oracle.
/// </summary>
public sealed class StreamLoadTests
{
    private const int RandomCases = 1000;
    private const int MaxReportedFailures = 10;

    private static readonly byte[] Prefix = Bytes.Utf8("junk before the content ");

    private static readonly (string Name, Func<byte[], Stream> Open)[] Shapes =
    [
        ("MemoryStream", content => new MemoryStream(content, writable: false)),
        ("MemoryStream at a non-zero Position", content => new MemoryStream(Bytes.Concat(Prefix, content), writable: false) { Position = Prefix.Length }),
        ("non-seekable, one byte per read", content => new NonSeekableStream(content, maxChunk: 1)),
        ("non-seekable, three bytes per read", content => new NonSeekableStream(content, maxChunk: 3)),
        ("seekable, one byte per read", content => new SeekableTestStream(content, maxChunk: 1)),
        ("seekable, at a non-zero Position", content => AtPosition(new SeekableTestStream(Bytes.Concat(Prefix, content)))),
        ("Length too short by one", content => new SeekableTestStream(content, lengthError: -1)),
        ("Length too short by half", content => new SeekableTestStream(content, lengthError: -(content.Length / 2))),
        ("Length too short, one byte per read", content => new SeekableTestStream(content, lengthError: -(content.Length / 2), maxChunk: 1)),
        ("Length below Position", content => AtPosition(new SeekableTestStream(Bytes.Concat(Prefix, content), lengthError: -(Prefix.Length + content.Length)))),
        ("Length too long by one", content => new SeekableTestStream(content, lengthError: 1)),
        ("Length too long by 64 KB", content => new SeekableTestStream(content, lengthError: 65536)),
        ("Length too long, at a non-zero Position", content => AtPosition(new SeekableTestStream(Bytes.Concat(Prefix, content), lengthError: 100))),
        ("Length beyond the largest array", content => new SeekableTestStream(content, lengthError: 1L << 40)),
        ("CanSeek but Length throws", content => new SeekableTestStream(content, lengthThrows: true)),
        ("CanSeek but Position throws", content => AtPosition(new SeekableTestStream(Bytes.Concat(Prefix, content), positionThrows: true))),
        ("Length throws IOException", content => new SeekableTestStream(content, lengthThrows: true, getterFailure: message => new IOException(message))),
        ("Position throws InvalidOperationException", content => AtPosition(new SeekableTestStream(Bytes.Concat(Prefix, content), positionThrows: true, getterFailure: message => new InvalidOperationException(message)))),
        ("Length throws ObjectDisposedException", content => new SeekableTestStream(content, lengthThrows: true, getterFailure: message => new ObjectDisposedException(message))),
        ("growing while read, a third visible at first", content => new GrowingStream(content, content.Length / 3, revealPerRead: 7)),
        ("growing while read, nothing visible at first", content => new GrowingStream(content, 0, revealPerRead: 4096)),
    ];

    private static readonly Lazy<IReadOnlyList<NamedBytes>> LazyContents = new(LoadContents);

    public static TheoryData<string> ShapeNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var (name, _) in Shapes)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ShapeNames))]
    public void Stream_keeps_exactly_the_remaining_bytes_and_reports_the_span_errors(string shape)
    {
        var open = Shapes.Single(s => s.Name == shape).Open;
        var failures = new List<string>();

        foreach (var content in LazyContents.Value)
        {
            var failure = Compare(content.Bytes, open(content.Bytes), open(content.Bytes));
            if (failure is not null && failures.Count < MaxReportedFailures)
            {
                failures.Add($"{content.Name} ({content.Bytes.Length} bytes): {failure}");
            }
        }

        failures.ShouldBeEmpty();
    }

    // Lengths around the 16 KB read size, chunk sizes down to one byte, lengths off by a little or a lot, refused
    // lengths and positions, and positions past a reported length.
    [Fact]
    public void Random_streams_load_exactly_what_the_reference_read_returns()
    {
        var random = new SplitMix64(0x5EED_F145UL);
        var failures = new List<string>();
        var lyingLengths = 0;

        for (var i = 0; i < RandomCases; i++)
        {
            var content = new byte[DrawLength(random)];
            for (var j = 0; j < content.Length; j++)
            {
                content[j] = (byte)random.NextUInt64();
            }

            var prefixLength = random.Next(2) == 0 ? 0 : random.Next(40);
            var lengthError = DrawLengthError(random, prefixLength + content.Length);
            var maxChunk = random.Next(4) switch
            {
                0 => 1,
                1 => 1 + random.Next(64),
                2 => 4096 + random.Next(20000),
                _ => int.MaxValue,
            };
            var lengthThrows = random.Next(8) == 0;
            var positionThrows = random.Next(8) == 0;
            lyingLengths += lengthError != 0 && !lengthThrows && !positionThrows ? 1 : 0;

            var source = Bytes.Concat(new byte[prefixLength], content);
            var failure = Compare(content, Open(), Open());
            if (failure is not null && failures.Count < MaxReportedFailures)
            {
                failures.Add($"case {i} (content {content.Length}, prefix {prefixLength}, length error {lengthError}, chunk {maxChunk}, "
                    + $"Length throws {lengthThrows}, Position throws {positionThrows}): {failure}");
            }

            Stream Open() => new SeekableTestStream(source, lengthError, maxChunk, lengthThrows, positionThrows) { Position = prefixLength };
        }

        failures.ShouldBeEmpty();
        lyingLengths.ShouldBeGreaterThan(RandomCases / 2, "cases whose Length is wrong and readable");
    }

    [Fact]
    public void Seekable_stream_load_allocates_about_the_file_once()
    {
#if NET
        var content = Bytes.Utf8("{\n  \"Pad\": { \"$value\": 1, \"$type\": \"number\" }" + new string(' ', 1 << 20) + "\n}\n");
        TokenDocument.Load(new MemoryStream(content, writable: false)).Errors.ShouldBeEmpty();
        TokenDocument.Load(content).Errors.ShouldBeEmpty();
        var stream = new MemoryStream(content, writable: false);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var fromStream = TokenDocument.Load(stream);
        var streamAllocated = GC.GetAllocatedBytesForCurrentThread() - before;

        before = GC.GetAllocatedBytesForCurrentThread();
        var fromSpan = TokenDocument.Load(content);
        var spanAllocated = GC.GetAllocatedBytesForCurrentThread() - before;

        fromStream.Source.ToArray().ShouldBe(content);
        fromSpan.Source.Length.ShouldBe(content.Length);
        streamAllocated.ShouldBeLessThan(content.Length * 11L / 10 + 16384, $"stream load of {content.Length} bytes");
        // GetAllocatedBytesForCurrentThread is not byte-exact: it can count in allocation-context quanta (about 8 KB), so
        // the comparison allows two quanta. The old growing buffer cost several times the content, far outside this.
        streamAllocated.ShouldBeLessThanOrEqualTo(spanAllocated + 16384, $"stream load against the span load ({spanAllocated} bytes)");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stream_stops_at_the_first_read_that_returns_zero(bool canSeek)
    {
        var failures = new List<string>();

        foreach (var content in LazyContents.Value)
        {
            var pauseAt = content.Bytes.Length / 2;
            var expected = ReferenceStreamRead.ReadAll(new PausingStream(content.Bytes, pauseAt, canSeek));

            var document = TokenDocument.Load(new PausingStream(content.Bytes, pauseAt, canSeek));

            var kept = document.Source.ToArray();
            if (!expected.SequenceEqual(content.Bytes.Take(pauseAt)) || !kept.SequenceEqual(expected))
            {
                failures.Add($"{content.Name}: kept {kept.Length} bytes, reference {expected.Length}, expected {pauseAt}");
            }
        }

        failures.ShouldBeEmpty();
    }

    // A stream that claims far more than it holds must not cost the claim: a claim above the up-front cap (64 MB) starts
    // on the growing path, which allocates about the content.
    [Fact]
    public void Stream_claiming_far_more_than_it_holds_loads_exactly_without_allocating_the_claim()
    {
        var content = Bytes.Utf8("{\"a\": { \"$value\": 1, \"$type\": \"number\" }" + new string(' ', 10 * 1024) + "}");
        const long claimed = 1536L * 1024 * 1024;

#if NET
        TokenDocument.Load(new MemoryStream(content, writable: false)).Errors.ShouldBeEmpty();
        var stream = new SeekableTestStream(content, lengthError: claimed - content.Length);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var document = TokenDocument.Load(stream);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan(1024L * 1024, $"stream of {content.Length} bytes claiming {claimed}");
#else
        var document = TokenDocument.Load(new SeekableTestStream(content, lengthError: claimed - content.Length));
#endif
        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(content);
    }

    // Loads one stream, reads the twin with the oracle, and returns what differs, or null.
    private static string? Compare(byte[] content, Stream stream, Stream twin)
    {
        var expected = ReferenceStreamRead.ReadAll(twin);
        if (!expected.SequenceEqual(content))
        {
            return "the reference read does not return the content (test setup)";
        }

        var fromSpan = TokenDocument.Load(content);
        var fromStream = TokenDocument.Load(stream);

        var kept = fromStream.Source.ToArray();
        if (!kept.SequenceEqual(expected))
        {
            return $"kept {kept.Length} bytes, expected {expected.Length}";
        }

        var errors = Describe(fromStream.Errors);
        var spanErrors = Describe(fromSpan.Errors);
        if (errors != spanErrors)
        {
            return $"errors [{errors}], span route [{spanErrors}]";
        }

        return stream.Read(new byte[1], 0, 1) == 0 ? null : "the stream was not read to its end";
    }

    private static string Describe(IReadOnlyList<TokenError> errors) =>
        string.Join("; ", errors.Select(e => $"{e.Kind} {e.Severity} {e.Line}:{e.Column} path={e.Path ?? "(none)"} {e.Message}"));

    private static SeekableTestStream AtPosition(SeekableTestStream stream)
    {
        stream.Position = Prefix.Length;
        return stream;
    }

    private static int DrawLength(SplitMix64 random) => random.Next(5) switch
    {
        0 => random.Next(3),
        1 => random.Next(200),
        2 => 16384 - 2 + random.Next(5),
        3 => 32768 - 2 + random.Next(5),
        _ => random.Next(70000),
    };

    private static long DrawLengthError(SplitMix64 random, int total) => random.Next(7) switch
    {
        0 => 0,
        1 => -1,
        2 => 1,
        3 => -random.Next(total + 50),
        4 => random.Next(100000),
        5 => 1L << (31 + random.Next(30)),
        _ => random.Next(2) == 0 ? -1 - random.Next(20) : 1 + random.Next(20),
    };

    private static List<NamedBytes> LoadContents()
    {
        var contents = new List<NamedBytes>
        {
            new("empty", []),
            new("one byte", Bytes.Utf8("{")),
            new("empty object", Bytes.Utf8("{}")),
            new("BOM only", Bytes.Hex("EF BB BF")),
            new("invalid UTF-8", Bytes.Concat(Bytes.Utf8("{\"a\": \""), Bytes.Hex("C3"), Bytes.Utf8("\"}"))),
            new("16 KB exactly", Bytes.Utf8("{" + new string(' ', 16382) + "}")),
            new("40 KB with a trailing comma", Bytes.Utf8("{\"a\": { \"$value\": 1, \"$type\": \"number\" }," + new string('\n', 40000) + "}")),
        };

        foreach (var name in Fixture.Names)
        {
            contents.Add(new NamedBytes(name, Fixture.ReadBytes(name)));
        }

        return contents;
    }
}

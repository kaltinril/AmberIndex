using System;
using System.IO;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// <c>TokenDocument.Load</c> from a stream, a string and UTF-8 bytes keeps the exact input bytes, reads
/// streams fully without seeking, and throws only for programmer errors.
/// </summary>
public sealed class LoadEntryPointTests
{
    private const string MinimalJson = "{\n  \"Enemy\": {\n    \"Speed\": { \"$value\": 120, \"$type\": \"number\" }\n  }\n}\n";

    [Fact]
    public void Stream_string_and_bytes_load_the_same_document()
    {
        var bytes = Bytes.Utf8(MinimalJson);

        var fromStream = TokenDocument.Load(new MemoryStream(bytes));
        var fromString = TokenDocument.Load(MinimalJson);
        var fromBytes = TokenDocument.Load(bytes);

        foreach (var document in new[] { fromStream, fromString, fromBytes })
        {
            document.Errors.ShouldBeEmpty();
            document.Source.ToArray().ShouldBe(bytes);
        }
    }

    [Fact]
    public void Overloads_with_options_load_the_same_document()
    {
        var bytes = Bytes.Utf8(MinimalJson);
        var options = new TokenLoadOptions { Strict = true };

        var fromStream = TokenDocument.Load(new MemoryStream(bytes), options);
        var fromString = TokenDocument.Load(MinimalJson, options);
        var fromBytes = TokenDocument.Load(bytes, options);

        foreach (var document in new[] { fromStream, fromString, fromBytes })
        {
            document.Errors.ShouldBeEmpty();
            document.Source.ToArray().ShouldBe(bytes);
        }
    }

    [Fact]
    public void Non_seekable_stream_delivering_small_chunks_loads_fully()
    {
        var bytes = Bytes.Utf8(MinimalJson);

        var document = TokenDocument.Load(new NonSeekableStream(bytes, maxChunk: 3));

        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(bytes);
    }

    [Fact]
    public void Stream_is_read_from_its_current_position_to_the_end()
    {
        var prefix = Bytes.Utf8("junk ");
        var content = Bytes.Utf8(MinimalJson);
        var stream = new MemoryStream(Bytes.Concat(prefix, content)) { Position = prefix.Length };

        var document = TokenDocument.Load(stream);

        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(content);
    }

    [Fact]
    public void Kept_bytes_are_a_copy_of_the_input()
    {
        var bytes = Bytes.Utf8(MinimalJson);
        var expected = (byte[])bytes.Clone();

        var document = TokenDocument.Load(bytes);
        bytes[0] = (byte)'X';

        document.Source.ToArray().ShouldBe(expected);
    }

    [Fact]
    public void Null_arguments_throw_ArgumentNullException()
    {
        var options = new TokenLoadOptions();
        var bytes = Bytes.Utf8(MinimalJson);

        Should.Throw<ArgumentNullException>(() => TokenDocument.Load((Stream)null!)).ParamName.ShouldBe("utf8Json");
        Should.Throw<ArgumentNullException>(() => TokenDocument.Load((Stream)null!, options)).ParamName.ShouldBe("utf8Json");
        Should.Throw<ArgumentNullException>(() => TokenDocument.Load((string)null!)).ParamName.ShouldBe("json");
        Should.Throw<ArgumentNullException>(() => TokenDocument.Load((string)null!, options)).ParamName.ShouldBe("json");
        Should.Throw<ArgumentNullException>(() => TokenDocument.Load(new MemoryStream(bytes), null!)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentNullException>(() => TokenDocument.Load(MinimalJson, null!)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentNullException>(() => TokenDocument.Load(bytes, null!)).ParamName.ShouldBe("options");
    }

    [Fact]
    public void Non_readable_stream_throws_ArgumentException()
    {
        Should.Throw<ArgumentException>(() => TokenDocument.Load(new WriteOnlyStream())).ParamName.ShouldBe("utf8Json");
    }

    [Fact]
    public void Stream_read_failure_propagates_unchanged()
    {
        var exception = Should.Throw<IOException>(() => TokenDocument.Load(new FailingStream()));

        exception.Message.ShouldBe("Simulated read failure.");
    }
}

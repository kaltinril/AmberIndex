using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// RawTokenValue (D-04) is a view over the exact UTF-8 slice of a document's immutable source buffer
/// (OM 2). No reader builds one yet, so these tests construct it over hand-made buffers, the way the
/// tree builder will: the value's bytes sit between other bytes of the file.
/// </summary>
public sealed class RawTokenValueTests
{
    [Theory]
    [InlineData("{\"colorSpace\": \"srgb\"}", RawValueKind.Object)]
    [InlineData("[1, 2]", RawValueKind.Array)]
    [InlineData("\"Shubby\"", RawValueKind.String)]
    [InlineData("1.50", RawValueKind.Number)]
    [InlineData("-0", RawValueKind.Number)]
    [InlineData("0", RawValueKind.Number)]
    [InlineData("true", RawValueKind.True)]
    [InlineData("false", RawValueKind.False)]
    [InlineData("null", RawValueKind.Null)]
    public void Kind_comes_from_the_first_byte_of_the_value(string json, RawValueKind expected)
    {
        var raw = InFile(json, "number");

        raw.Kind.ShouldBe(expected);
    }

    [Fact]
    public void Kind_skips_leading_insignificant_whitespace_and_the_bytes_keep_it()
    {
        var raw = InFile(" \t\r\n[1]", null);

        raw.Kind.ShouldBe(RawValueKind.Array);
        raw.GetRawText().ShouldBe(" \t\r\n[1]");
    }

    [Fact]
    public void Utf8_is_exactly_the_slice_not_the_surrounding_file()
    {
        var source = Encoding.UTF8.GetBytes("{\"a\": {\"$value\": 1.50, \"$type\": \"number\"}}");
        var start = IndexOf(source, "1.50");

        var raw = new RawTokenValue(source, start, 4, "number");

        raw.Utf8.ToArray().ShouldBe(Encoding.UTF8.GetBytes("1.50"));
        raw.Kind.ShouldBe(RawValueKind.Number);
    }

    [Fact]
    public void Utf8_keeps_non_ASCII_bytes_and_escapes_as_written()
    {
        // A literal e-acute (C3 A9) followed by the escape sequence \u00e9, which must stay six bytes.
        var expected = new byte[] { 0x22, 0xC3, 0xA9, 0x5C, 0x75, 0x30, 0x30, 0x65, 0x39, 0x22 };

        var raw = InFile("\"\u00e9\\u00e9\"", "vendor.label");

        raw.Utf8.ToArray().ShouldBe(expected);
        raw.Kind.ShouldBe(RawValueKind.String);
    }

    [Fact]
    public void GetRawText_returns_the_source_text_with_escapes_and_astral_characters_unchanged()
    {
        const string json = "\"Caf\u00e9 \\u00e9 \U0001F3A8 \\\"q\\\" \\\\ \\/\"";

        var raw = InFile(json, "string");

        raw.GetRawText().ShouldBe(json);
        raw.Utf8.ToArray().ShouldBe(Encoding.UTF8.GetBytes(json));
    }

    [Fact]
    public void GetRawText_keeps_comments_and_trailing_commas_of_a_lenient_value()
    {
        const string json = "{\n  \"colorSpace\": \"srgb\", /* note */\n  \"components\": [1, 0.5, 0,],\n}";

        var raw = InFile(json, "color");

        raw.GetRawText().ShouldBe(json);
        raw.Kind.ShouldBe(RawValueKind.Object);
    }

    [Fact]
    public void ToString_is_the_raw_text()
    {
        var raw = InFile("[1.50, 2e3]", "cubicBezier");

        raw.ToString().ShouldBe("[1.50, 2e3]");
    }

    [Fact]
    public void Type_is_the_type_string_as_written_or_null()
    {
        InFile("true", "boolean").Type.ShouldBe("boolean");
        InFile("1", "Vendor.Thing").Type.ShouldBe("Vendor.Thing");
        InFile("1", null).Type.ShouldBeNull();
    }

    [Fact]
    public void Utf8_is_a_view_over_the_source_buffer_not_a_copy()
    {
        var source = Encoding.UTF8.GetBytes("{\"$value\": \"x\"}");
        var start = IndexOf(source, "\"x\"");

        var raw = new RawTokenValue(source, start, 3, "string");

        MemoryMarshal.TryGetArray(raw.Utf8, out var segment).ShouldBeTrue();
        segment.Array.ShouldBeSameAs(source);
        segment.Offset.ShouldBe(start);
        segment.Count.ShouldBe(3);
    }

    [Fact]
    public void A_value_stays_valid_after_a_copy_on_write_edit_produces_a_new_buffer()
    {
        var version1 = Encoding.UTF8.GetBytes("{\"a\": {\"$value\": 1.50}, \"b\": {\"$value\": [1, 2]}}");
        var rawA = new RawTokenValue(version1, IndexOf(version1, "1.50"), 4, "number");
        var rawB = new RawTokenValue(version1, IndexOf(version1, "[1, 2]"), 6, null);

        // An edit (OM 2) copies into a new array and never writes to the old one.
        var version2 = Encoding.UTF8.GetBytes("{\"a\": {\"$value\": 2}, \"b\": {\"$value\": [3]}}");
        var rawA2 = new RawTokenValue(version2, IndexOf(version2, "2}"), 1, "number");

        rawA.GetRawText().ShouldBe("1.50");
        rawB.GetRawText().ShouldBe("[1, 2]");
        rawA2.GetRawText().ShouldBe("2");
    }

    [Fact]
    public void Default_value_is_empty_with_no_type_and_has_no_kind()
    {
        var raw = default(RawTokenValue);

        raw.Utf8.IsEmpty.ShouldBeTrue();
        raw.Type.ShouldBeNull();
        raw.GetRawText().ShouldBe(string.Empty);
        raw.ToString().ShouldBe(string.Empty);
        Should.Throw<InvalidOperationException>(() => raw.Kind);
    }

    [Fact]
    public void Constructor_rejects_a_null_source()
    {
        var ex = Should.Throw<ArgumentNullException>(() => new RawTokenValue(null!, 0, 1, null));

        ex.ParamName.ShouldBe("source");
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(4, 1)]
    [InlineData(2, 3)]
    public void Constructor_rejects_a_slice_outside_the_source(int start, int length)
    {
        var source = Encoding.UTF8.GetBytes("1234");

        Should.Throw<ArgumentOutOfRangeException>(() => new RawTokenValue(source, start, length, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n")]
    [InlineData("x")]
    [InlineData("// c\n1")]
    public void Constructor_rejects_a_slice_that_does_not_start_a_JSON_value(string text)
    {
        var source = Encoding.UTF8.GetBytes(text);

        Should.Throw<ArgumentException>(() => new RawTokenValue(source, 0, source.Length, null));
    }

    // API draft section 1.5: System.Text.Json interop is the consumer's. This pins the documented recipe
    // against the bytes RawTokenValue exposes, on net10.0 and on the netstandard2.0 System.Text.Json asset.
    [Theory]
    [InlineData("1.50")]
    [InlineData("-0")]
    [InlineData("1e3")]
    [InlineData("[1.50, 2E+3]")]
    [InlineData("{\"value\": 1.50, \"unit\": \"px\"}")]
    public void Documented_JsonElement_recipe_keeps_the_exact_lexemes(string json)
    {
        var raw = InFile(json, "dimension");

        var element = ParseLikeTheDocsSay(raw);

        element.GetRawText().ShouldBe(json);
    }

    [Fact]
    public void Documented_JsonElement_recipe_reads_a_lenient_value_with_comments_and_trailing_commas()
    {
        var raw = InFile("{\"components\": [1, 0.50,], /* note */ \"alpha\": 1,}", "color");

        var element = ParseLikeTheDocsSay(raw);

        element.ValueKind.ShouldBe(JsonValueKind.Object);
        element.GetProperty("components")[1].GetRawText().ShouldBe("0.50");
        element.GetProperty("alpha").GetRawText().ShouldBe("1");
    }

    private static JsonElement ParseLikeTheDocsSay(RawTokenValue raw)
    {
        using var document = JsonDocument.Parse(raw.Utf8, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return document.RootElement.Clone();
    }

    // Puts the value inside a token in a file, so the slice never starts at offset 0 or ends at the array end.
    private static RawTokenValue InFile(string json, string? type)
    {
        const string prefix = "{\"t\": {\"$value\": ";
        var source = Encoding.UTF8.GetBytes(prefix + json + "}}");
        var start = Encoding.UTF8.GetByteCount(prefix);
        return new RawTokenValue(source, start, Encoding.UTF8.GetByteCount(json), type);
    }

    private static int IndexOf(byte[] source, string text)
    {
        var needle = Encoding.UTF8.GetBytes(text);
        for (var i = 0; i <= source.Length - needle.Length; i++)
        {
            if (source.AsSpan(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        throw new ArgumentException($"'{text}' is not in the source.", nameof(text));
    }
}

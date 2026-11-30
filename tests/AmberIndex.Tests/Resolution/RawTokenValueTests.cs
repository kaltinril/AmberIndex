using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// RawTokenValue (D-04) is a view over the exact UTF-8 slice of a document's immutable source buffer
/// (plan/done/phase-01-appendix/object-model.md section 2). That a value survives a later edit or reload is
/// a document property, tested with copy-on-write edits in Phase 03. No reader builds one yet, so these tests construct it over hand-made buffers, the way the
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
    public void Same_text_and_type_from_different_arrays_and_offsets_are_equal_with_equal_hashes()
    {
        var first = InFile("{\"value\": 1.50, \"unit\": \"px\"}", "dimension");
        var otherSource = Encoding.UTF8.GetBytes("[{\"value\": 1.50, \"unit\": \"px\"}]");
        var second = new RawTokenValue(otherSource, 1, otherSource.Length - 2, "dimension");

        first.Equals(second).ShouldBeTrue();
        first.Equals((object)second).ShouldBeTrue();
        (first == second).ShouldBeTrue();
        (first != second).ShouldBeFalse();
        first.GetHashCode().ShouldBe(second.GetHashCode());
    }

    [Theory]
    [InlineData("number", "Number")]
    [InlineData("number", null)]
    [InlineData(null, "string")]
    public void A_different_type_is_not_equal(string? leftType, string? rightType)
    {
        var left = InFile("1", leftType);
        var right = InFile("1", rightType);

        left.Equals(right).ShouldBeFalse();
        (left == right).ShouldBeFalse();
        (left != right).ShouldBeTrue();
    }

    [Theory]
    [InlineData("[1,2]", "[1, 2]")]
    [InlineData("1.50", "1.5")]
    [InlineData("\"\\u0041\"", "\"A\"")]
    [InlineData("1", " 1")]
    public void Different_bytes_are_not_equal_even_when_only_whitespace_or_spelling_differs(string left, string right)
    {
        // Byte equality; Phase 07's whitespace- and comment-insensitive comparison (T07.2.3) is separate.
        InFile(left, "number").Equals(InFile(right, "number")).ShouldBeFalse();
        (InFile(left, "number") == InFile(right, "number")).ShouldBeFalse();
    }

    [Fact]
    public void Two_default_values_are_equal_and_a_default_differs_from_any_constructed_value()
    {
        var empty = default(RawTokenValue);

        empty.Equals(default(RawTokenValue)).ShouldBeTrue();
        (empty == default(RawTokenValue)).ShouldBeTrue();
        empty.GetHashCode().ShouldBe(default(RawTokenValue).GetHashCode());
        empty.Equals(InFile("null", null)).ShouldBeFalse();
        (InFile("null", null) != empty).ShouldBeTrue();
    }

    [Fact]
    public void Equals_object_is_false_for_null_and_other_types()
    {
        var raw = InFile("1", "number");

        raw.Equals(null).ShouldBeFalse();
        raw.Equals("1").ShouldBeFalse();
    }

    [Fact]
    public void A_value_built_with_a_known_kind_has_that_kind_and_equals_the_classified_one()
    {
        var source = Encoding.UTF8.GetBytes("{\"$value\": [1, 2]}");
        var start = IndexOf(source, "[1, 2]");

        var known = new RawTokenValue(source, start, 6, RawValueKind.Array, "cubicBezier");

        known.Kind.ShouldBe(RawValueKind.Array);
        known.GetRawText().ShouldBe("[1, 2]");
        known.Type.ShouldBe("cubicBezier");
        known.ShouldBe(new RawTokenValue(source, start, 6, "cubicBezier"));
    }

    [Fact]
    public void A_slice_may_end_exactly_at_the_end_of_the_source()
    {
        var raw = new RawTokenValue(Encoding.UTF8.GetBytes("1234"), 2, 2, "number");

        raw.GetRawText().ShouldBe("34");
        raw.Kind.ShouldBe(RawValueKind.Number);
    }

    [Fact]
    public void A_slice_may_cover_the_whole_source()
    {
        var raw = new RawTokenValue(Encoding.UTF8.GetBytes("[1]"), 0, 3, null);

        raw.GetRawText().ShouldBe("[1]");
        raw.Kind.ShouldBe(RawValueKind.Array);
    }

    [Fact]
    public void Large_string_and_array_values_keep_every_byte()
    {
        var text = "\"" + new string('a', 100_000) + "\"";
        var array = "[" + string.Join(",", new string[25_000].Select((_, i) => (i % 10).ToString(CultureInfo.InvariantCulture))) + "]";

        var rawText = InFile(text, "vendor.blob");
        var rawArray = InFile(array, null);

        rawText.Kind.ShouldBe(RawValueKind.String);
        rawText.GetRawText().ShouldBe(text);
        rawArray.Kind.ShouldBe(RawValueKind.Array);
        rawArray.Utf8.Length.ShouldBe(array.Length);
        rawArray.GetRawText().ShouldBe(array);
    }

    [Theory]
    [InlineData("1e400")]
    [InlineData("-1e-400")]
    [InlineData("0.1000000000000000055511151231257827021181583404541015625")]
    [InlineData("123456789012345678901234567890")]
    public void Number_lexemes_beyond_double_range_or_precision_round_trip(string json)
    {
        var raw = InFile(json, "number");

        raw.Kind.ShouldBe(RawValueKind.Number);
        raw.GetRawText().ShouldBe(json);
    }

    [Fact]
    public void Deeply_nested_values_are_classified_by_their_first_byte_without_walking_them()
    {
        var json = new string('[', 10_000) + new string(']', 10_000);

        var raw = InFile(json, null);

        raw.Kind.ShouldBe(RawValueKind.Array);
        raw.GetRawText().ShouldBe(json);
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

        ex.GetType().ShouldBe(typeof(ArgumentNullException));
        ex.ParamName.ShouldBe("source");
    }

    [Theory]
    [InlineData(-1, 1, "start")]
    [InlineData(5, 0, "start")]
    [InlineData(0, -1, "length")]
    [InlineData(4, 1, "length")]
    [InlineData(2, 3, "length")]
    public void Constructor_rejects_a_slice_outside_the_source(int start, int length, string paramName)
    {
        var source = Encoding.UTF8.GetBytes("1234");

        var ex = Should.Throw<ArgumentOutOfRangeException>(() => new RawTokenValue(source, start, length, null));

        ex.GetType().ShouldBe(typeof(ArgumentOutOfRangeException));
        ex.ParamName.ShouldBe(paramName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n")]
    [InlineData("x")]
    [InlineData("// c\n1")]
    [InlineData("/* c */1")]
    [InlineData("\f1")]
    public void Constructor_rejects_a_slice_that_does_not_start_a_JSON_value(string text)
    {
        AssertRejected(Encoding.UTF8.GetBytes(text));
    }

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'1' })] // UTF-8 BOM
    [InlineData(new byte[] { 0xC2, 0xA0, (byte)'1' })] // U+00A0 no-break space, not JSON whitespace
    public void Constructor_rejects_a_slice_starting_with_non_JSON_bytes(byte[] source)
    {
        AssertRejected(source);
    }

    private static void AssertRejected(byte[] source)
    {
        var ex = Should.Throw<ArgumentException>(() => new RawTokenValue(source, 0, source.Length, null));

        ex.GetType().ShouldBe(typeof(ArgumentException));
        ex.ParamName.ShouldBe("start");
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

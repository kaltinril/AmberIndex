using System.IO;
using System.Linq;
using System.Text;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// Content that cannot load becomes exactly one Error-severity <see cref="TokenError"/> with a 1-based line
/// and a column counted in UTF-16 code units; <c>Load</c> never throws for it, the kept bytes equal the
/// input, and <c>Strict</c> changes nothing about these kinds.
/// </summary>
public sealed class LoadErrorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Truncated_json_is_MalformedJson_at_the_end_of_the_input(bool strict)
    {
        var input = Bytes.Utf8("{\"Enemy\": {\"Speed\": {\"$value\": 120");

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 1, column: 35);
    }

    [Theory]
    [InlineData("42", 1, 1)]
    [InlineData("\"text\"", 1, 1)]
    [InlineData("[1, 2]", 1, 1)]
    [InlineData("true", 1, 1)]
    [InlineData("null", 1, 1)]
    [InlineData("\n  [{\"a\": 1}]", 2, 3)]
    [InlineData("/* c */ 7", 1, 9)]
    public void Root_value_that_is_not_an_object_is_MalformedJson_at_the_root_value(string json, int line, int column)
    {
        foreach (var strict in new[] { false, true })
        {
            var input = Bytes.Utf8(json);

            var document = Load(input, strict);

            ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line, column);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Column_counts_utf16_code_units_on_a_non_ascii_line(bool strict)
    {
        // Line 2 before the error: 19 bytes but 14 UTF-16 code units ("\u00EF" is 2 bytes, "\u20AC" 3, U+1F600 4 bytes and a surrogate pair).
        var input = Bytes.Utf8("{\n  \"na\u00EFve\u20AC\U0001F600\": x\n}");

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 2, column: 15);
    }

    [Theory]
    [InlineData("{\r\n\"a\": 1,\r\n\"b\": x\r\n}")]
    [InlineData("{\n\"a\": 1,\n\"b\": x\n}")]
    [InlineData("{\r\"a\": 1,\r\"b\": x\r}")]
    [InlineData("{\n\"a\": 1,\r\n\"b\": x\r}")]
    public void Lines_break_at_crlf_lf_and_cr(string json)
    {
        var input = Bytes.Utf8(json);

        var document = Load(input, strict: false);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 3, column: 6);
    }

    [Fact]
    public void Lines_inside_a_block_comment_count()
    {
        var input = Bytes.Utf8("{\n/* one\ntwo */ \"a\": x}");

        var document = Load(input, strict: false);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 3, column: 13);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_second_root_value_is_MalformedJson(bool strict)
    {
        var input = Bytes.Utf8("{} {}");

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 1, column: 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_bom_not_at_offset_zero_is_MalformedJson(bool strict)
    {
        // The first BOM is the kept prefix and is not a column; the second is content.
        var input = Bytes.Concat(Bytes.Hex("EF BB BF EF BB BF"), Bytes.Utf8("{}"));

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 1, column: 1);
    }

    // Reader limitations (object model, section 2): pinned so a reader change that lifts them is noticed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_comment_between_a_property_name_and_its_colon_is_MalformedJson(bool strict)
    {
        var input = Bytes.Utf8("{\"a\" /* c */ : {\"$value\": 1, \"$type\": \"number\"}}");

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 1, column: 6);
    }

    [Theory]
    [InlineData(0x2028)]
    [InlineData(0x2029)]
    public void A_line_comment_containing_a_unicode_line_or_paragraph_separator_is_MalformedJson(int separator)
    {
        foreach (var strict in new[] { false, true })
        {
            var input = Bytes.Utf8("{\n// note" + (char)separator + "more\n\"a\": {\"$value\": 1, \"$type\": \"number\"}}");

            var document = Load(input, strict);

            // The reader reports this error at the start of the comment.
            ShouldHaveSingleError(document, input, TokenErrorKind.MalformedJson, line: 2, column: 1);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\t \r\n")]
    [InlineData("// only a comment\n")]
    [InlineData("/* only a comment */")]
    [InlineData("\uFEFF")]
    [InlineData("\uFEFF\n")]
    public void Input_with_no_json_value_is_MissingRootValue_with_no_position(string json)
    {
        foreach (var strict in new[] { false, true })
        {
            var input = Bytes.Utf8(json);

            var document = Load(input, strict);

            ShouldHaveSingleError(document, input, TokenErrorKind.MissingRootValue, line: 0, column: 0);
        }
    }

    [Theory]
    [InlineData("FF", 8)]
    [InlineData("80", 8)]
    [InlineData("C0 AF", 8)]
    [InlineData("C1 BF", 8)]
    [InlineData("E0 80 AF", 8)]
    [InlineData("E0 9F BF", 8)]
    [InlineData("F0 80 80 AF", 8)]
    [InlineData("F0 8F BF BF", 8)]
    [InlineData("ED A0 80", 8)]
    [InlineData("ED BF BF", 8)]
    [InlineData("F4 90 80 80", 8)]
    [InlineData("F5 80 80 80", 8)]
    [InlineData("F8 88 80 80 80", 8)]
    [InlineData("C3", 8)]
    [InlineData("E2 82", 8)]
    [InlineData("F0 9F 98", 8)]
    [InlineData("C3 A9 FF", 9)]
    [InlineData("F0 9F 98 80 FF", 10)]
    [InlineData("E2 82 AC C3 28", 9)]
    public void Invalid_utf8_inside_a_string_is_InvalidUtf8_at_the_first_bad_byte(string insertedHex, int column)
    {
        foreach (var strict in new[] { false, true })
        {
            var input = Bytes.Concat(Bytes.Utf8("{\"a\": \""), Bytes.Hex(insertedHex), Bytes.Utf8("\"}"));

            var document = Load(input, strict);

            ShouldHaveSingleError(document, input, TokenErrorKind.InvalidUtf8, line: 1, column);
        }
    }

    [Fact]
    public void Invalid_utf8_in_a_property_name_is_InvalidUtf8()
    {
        var input = Bytes.Concat(Bytes.Utf8("{\""), Bytes.Hex("FF"), Bytes.Utf8("\": {}}"));

        var document = Load(input, strict: false);

        ShouldHaveSingleError(document, input, TokenErrorKind.InvalidUtf8, line: 1, column: 3);
    }

    [Fact]
    public void Invalid_utf8_in_a_comment_is_InvalidUtf8()
    {
        var input = Bytes.Concat(Bytes.Utf8("{\n  // a "), Bytes.Hex("C0 80"), Bytes.Utf8("\n}"));

        var document = Load(input, strict: false);

        ShouldHaveSingleError(document, input, TokenErrorKind.InvalidUtf8, line: 2, column: 8);
    }

    [Fact]
    public void A_truncated_sequence_at_the_end_of_the_input_is_InvalidUtf8()
    {
        var input = Bytes.Concat(Bytes.Utf8("{}\n"), Bytes.Hex("E2 82"));

        var document = Load(input, strict: false);

        ShouldHaveSingleError(document, input, TokenErrorKind.InvalidUtf8, line: 2, column: 1);
    }

    [Fact]
    public void Invalid_utf8_after_a_bom_is_positioned_after_the_bom()
    {
        var input = Bytes.Concat(Bytes.Hex("EF BB BF"), Bytes.Utf8("{\"a\": \""), Bytes.Hex("FF"), Bytes.Utf8("\"}"));

        var document = Load(input, strict: false);

        ShouldHaveSingleError(document, input, TokenErrorKind.InvalidUtf8, line: 1, column: 8);
    }

    [Theory]
    [InlineData("7F")]
    [InlineData("C2 80")]
    [InlineData("DF BF")]
    [InlineData("E0 A0 80")]
    [InlineData("ED 9F BF")]
    [InlineData("EE 80 80")]
    [InlineData("EF BF BF")]
    [InlineData("F0 90 80 80")]
    [InlineData("F4 8F BF BF")]
    public void Utf8_boundary_code_points_load(string insertedHex)
    {
        var input = Bytes.Concat(Bytes.Utf8("{\"a\": \""), Bytes.Hex(insertedHex), Bytes.Utf8("\"}"));

        var document = Load(input, strict: true);

        // "a" is a note member (D-03), an error under Strict; nothing is wrong with the document or its text.
        document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe([(TokenErrorKind.InvalidMember, TokenErrorSeverity.Error, (string?)"", 1, 2)]);
        document.Source.ToArray().ShouldBe(input);
    }

    // The surrogate is built in code: theory data serialization replaces an unpaired surrogate with U+FFFD.
    [Theory]
    [InlineData("x", 0xD800, "y", 9)]
    [InlineData("x", 0xDC00, "y", 9)]
    [InlineData("\u00E9", 0xD83D, "", 9)]
    [InlineData("\U0001F600", 0xDE00, "", 10)]
    public void String_with_an_unpaired_surrogate_is_InvalidUtf8(string before, int surrogate, string after, int column)
    {
        var json = "{\"a\": \"" + before + (char)surrogate + after + "\"}";
        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(json, new TokenLoadOptions { Strict = strict });

            // No exact UTF-8 form exists, so the kept bytes are the replacement-character encoding.
            var expectedBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetBytes(json);
            ShouldHaveSingleError(document, expectedBytes, TokenErrorKind.InvalidUtf8, line: 1, column);
        }
    }

    [Theory]
    [InlineData("FF FE 7B 00 7D 00", "UTF-16 little-endian")]
    [InlineData("FE FF 00 7B 00 7D", "UTF-16 big-endian")]
    [InlineData("FF FE 00 00 7B 00 00 00 7D 00 00 00", "UTF-32 little-endian")]
    [InlineData("00 00 FE FF 00 00 00 7B 00 00 00 7D", "UTF-32 big-endian")]
    public void Utf16_or_utf32_bom_is_UnsupportedEncoding_naming_the_encoding(string hex, string encodingName)
    {
        foreach (var strict in new[] { false, true })
        {
            var input = Bytes.Hex(hex);

            var document = Load(input, strict);

            ShouldHaveSingleError(document, input, TokenErrorKind.UnsupportedEncoding, line: 1, column: 1);
            document.Errors[0].Message.ShouldContain(encodingName, Case.Sensitive);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nesting_beyond_64_levels_is_NestingTooDeep_at_the_opening_bracket(bool strict)
    {
        // The root object is level 1, so 64 arrays inside it are level 65.
        var input = Bytes.Utf8("{\"a\": " + new string('[', 64) + new string(']', 64) + "}");

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.NestingTooDeep, line: 1, column: 70);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nesting_beyond_64_object_levels_is_NestingTooDeep_at_the_opening_brace(bool strict)
    {
        // The root object is level 1; the k-th nested "a":{ opens level k + 1 with its brace at column 5k + 1.
        var input = Bytes.Utf8("{" + Repeat("\"a\":{", 64) + new string('}', 65));

        var document = Load(input, strict);

        ShouldHaveSingleError(document, input, TokenErrorKind.NestingTooDeep, line: 1, column: 321);
    }

    [Fact]
    public void Nesting_of_exactly_64_object_levels_loads()
    {
        var input = Bytes.Utf8("{" + Repeat("\"a\":{", 63) + new string('}', 64));

        var document = Load(input, strict: true);

        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(input);
    }

    [Fact]
    public void Malformed_json_through_the_stream_and_string_overloads_reports_the_same_position()
    {
        const string Json = "{\n  \"a\": x\n}";
        var input = Bytes.Utf8(Json);

        ShouldHaveSingleError(TokenDocument.Load(new MemoryStream(input)), input, TokenErrorKind.MalformedJson, line: 2, column: 8);
        ShouldHaveSingleError(TokenDocument.Load(new NonSeekableStream(input, maxChunk: 3)), input, TokenErrorKind.MalformedJson, line: 2, column: 8);
        ShouldHaveSingleError(TokenDocument.Load(Json), input, TokenErrorKind.MalformedJson, line: 2, column: 8);
        ShouldHaveSingleError(TokenDocument.Load(Json, new TokenLoadOptions { Strict = true }), input, TokenErrorKind.MalformedJson, line: 2, column: 8);
    }

    [Fact]
    public void Invalid_utf8_through_the_stream_overload_reports_its_position()
    {
        var input = Bytes.Concat(Bytes.Utf8("{\n\"a\": \""), Bytes.Hex("FF"), Bytes.Utf8("\"}"));

        ShouldHaveSingleError(TokenDocument.Load(new NonSeekableStream(input, maxChunk: 2)), input, TokenErrorKind.InvalidUtf8, line: 2, column: 7);
    }

    [Fact]
    public void Nesting_of_exactly_64_levels_loads()
    {
        var input = Bytes.Utf8("{\"a\": " + new string('[', 63) + new string(']', 63) + "}");

        var document = Load(input, strict: true);

        // "a" is a note member (D-03), an error under Strict; nothing is wrong with the document.
        document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe([(TokenErrorKind.InvalidMember, TokenErrorSeverity.Error, (string?)"", 1, 2)]);
        document.Root.ShouldNotBeNull();
        document.Source.ToArray().ShouldBe(input);
    }

    [Fact]
    public void Message_does_not_dump_file_contents()
    {
        var input = Bytes.Utf8("{\"secret-token-name\": nope}");

        var document = Load(input, strict: false);

        document.Errors.ShouldHaveSingleItem().Message.ShouldNotContain("secret-token-name", Case.Sensitive);
        document.Errors[0].Message.ShouldNotContain("nope", Case.Sensitive);
        document.Errors[0].Message.ShouldNotBeNullOrWhiteSpace();
    }

    private static string Repeat(string text, int count)
    {
        var builder = new StringBuilder(text.Length * count);
        for (var i = 0; i < count; i++)
        {
            builder.Append(text);
        }

        return builder.ToString();
    }

    private static TokenDocument Load(byte[] input, bool strict) =>
        TokenDocument.Load(input, new TokenLoadOptions { Strict = strict });

    private static void ShouldHaveSingleError(TokenDocument document, byte[] expectedSource, TokenErrorKind kind, int line, int column)
    {
        var error = document.Errors.ShouldHaveSingleItem();
        error.Kind.ShouldBe(kind);
        error.Severity.ShouldBe(TokenErrorSeverity.Error);
        error.Path.ShouldBeNull();
        error.Line.ShouldBe(line, "line");
        error.Column.ShouldBe(column, "column");
        error.Message.ShouldNotBeNullOrWhiteSpace();
        document.Source.ToArray().ShouldBe(expectedSource);
    }
}

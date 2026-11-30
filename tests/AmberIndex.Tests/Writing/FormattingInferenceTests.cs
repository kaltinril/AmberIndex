using System;
using System.Text;
using AmberIndex.Tests.Support;
using AmberIndex.Writing;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// New text copies the file it lands in (F03.4): the document profile comes from the whole file, and an insertion point
/// takes the indent, line break and colon spacing of the container's own members before the document's.
/// </summary>
public sealed class FormattingInferenceTests
{
    [Fact]
    public void Default_profile_is_two_space_lf_with_a_final_newline()
    {
        var profile = FormattingProfile.Default;

        profile.IndentUnit.ShouldBe("  ");
        profile.Newline.ShouldBe("\n");
        profile.NameSeparator.ShouldBe(": ");
        profile.FinalNewline.ShouldBeTrue();
        profile.Compact.ShouldBeFalse();
        profile.TrailingCommas.ShouldBeFalse();
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("    ")]
    [InlineData("\t")]
    public void Indent_unit_is_inferred(string unit)
    {
        var source = Bytes.Utf8("{\n" + unit + "\"a\": {\n" + unit + unit + "\"$value\": 1\n" + unit + "},\n" + unit + "\"b\": {}\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe(unit);
        formatting.ForInsertion(OffsetOf(source, "\"a\": {")).MemberIndent.ShouldBe(unit + unit);
    }

    [Fact]
    public void An_empty_container_indents_one_unit_past_the_line_it_opens_on()
    {
        var source = Bytes.Utf8("{\n\t\"a\": {\n\t\t\"b\": {}\n\t}\n}\n");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"b\": {"));

        insertion.MemberIndent.ShouldBe("\t\t\t");
        insertion.ClosingIndent.ShouldBe("\t\t");
    }

    [Fact]
    public void Fixture_with_bom_crlf_four_spaces_and_no_final_newline_is_inferred()
    {
        var source = Fixture.ReadBytes("number-crlf-4space-bom-no-final-newline.tokens.json");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("    ");
        formatting.Profile.Newline.ShouldBe("\r\n");
        formatting.Profile.NameSeparator.ShouldBe(": ");
        formatting.Profile.FinalNewline.ShouldBeFalse();
        formatting.Profile.Compact.ShouldBeFalse();

        // The root brace follows the BOM, which is not indentation.
        var root = formatting.ForInsertion(3);
        root.MemberIndent.ShouldBe("    ");
        root.ClosingIndent.ShouldBe(string.Empty);
        root.Newline.ShouldBe("\r\n");
        formatting.ForInsertion(OffsetOf(source, "\"submersion\": {")).MemberIndent.ShouldBe("            ");
    }

    [Fact]
    public void Fixture_with_lf_and_two_spaces_is_inferred()
    {
        var source = Fixture.ReadBytes("number-lf-2space.tokens.json");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("  ");
        formatting.Profile.Newline.ShouldBe("\n");
        formatting.Profile.FinalNewline.ShouldBeTrue();
        formatting.ForInsertion(OffsetOf(source, "\"large\": {")).MemberIndent.ShouldBe("      ");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void Newline_style_is_inferred(string newline)
    {
        var source = Bytes.Utf8("{" + newline + "  \"a\": 1" + newline + "}" + newline);

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.Newline.ShouldBe(newline);
        formatting.ForInsertion(0).Newline.ShouldBe(newline);
    }

    [Fact]
    public void Mixed_endings_take_the_majority()
    {
        var source = Bytes.Utf8("{\r\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": 3\r\n}\r\n");

        DocumentFormatting.Infer(source).Profile.Newline.ShouldBe("\r\n");
    }

    [Fact]
    public void Mixed_endings_in_a_tie_take_the_first()
    {
        var source = Bytes.Utf8("{\n  \"a\": 1\r\n}");

        DocumentFormatting.Infer(source).Profile.Newline.ShouldBe("\n");
    }

    [Fact]
    public void Insertion_newline_comes_from_the_containers_own_line_breaks()
    {
        var source = Bytes.Utf8("{\r\n  \"a\": {\n    \"x\": 1\n  },\r\n  \"b\": 1\r\n}\r\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.Newline.ShouldBe("\r\n");
        formatting.ForInsertion(OffsetOf(source, "\"a\": {")).Newline.ShouldBe("\n");
        formatting.ForInsertion(0).Newline.ShouldBe("\r\n");
    }

    [Theory]
    [InlineData("\n", true)]
    [InlineData("", false)]
    public void Final_newline_is_inferred(string end, bool expected)
    {
        var source = Bytes.Utf8("{\n  \"a\": 1\n}" + end);

        DocumentFormatting.Infer(source).Profile.FinalNewline.ShouldBe(expected);
    }

    [Theory]
    [InlineData(":")]
    [InlineData(": ")]
    [InlineData(" : ")]
    public void Colon_spacing_is_inferred(string separator)
    {
        var source = Bytes.Utf8("{\n  \"a\"" + separator + "{\n    \"$value\"" + separator + "1\n  }\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.NameSeparator.ShouldBe(separator);
        formatting.ForInsertion(OffsetOf(source, "{\n    ")).NameSeparator.ShouldBe(separator);
    }

    [Fact]
    public void A_separator_holding_a_comment_or_a_line_break_is_not_a_sample()
    {
        // A comment before the colon is not loadable JSON, so only one after it can occur.
        var source = Bytes.Utf8("{\n  \"a\": /* c */ 1,\n  \"b\":\n    2,\n  \"c\":3\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.NameSeparator.ShouldBe(":");
        formatting.ForInsertion(0).NameSeparator.ShouldBe(":");
    }

    [Fact]
    public void Compact_single_line_file_stays_on_one_line()
    {
        var source = Bytes.Utf8("{\"a\":{\"$value\":1,\"$type\":\"number\"},\"b\":{}}");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.Compact.ShouldBeTrue();
        formatting.Profile.NameSeparator.ShouldBe(":");
        formatting.Profile.InlineGap.ShouldBe(string.Empty);
        formatting.Profile.FinalNewline.ShouldBeFalse();

        var root = formatting.ForInsertion(0);
        root.ContainerIsSingleLine.ShouldBeTrue();
        root.MemberOnOwnLine.ShouldBeFalse();
        root.InlineGap.ShouldBe(string.Empty);

        var empty = formatting.ForInsertion(OffsetOf(source, "\"b\":{"));
        empty.ContainerIsSingleLine.ShouldBeTrue();
        empty.MemberOnOwnLine.ShouldBeFalse();
    }

    [Fact]
    public void Expanded_file_is_not_compact()
    {
        var source = Bytes.Utf8("{\n  \"a\": 1\n}\n");

        var root = DocumentFormatting.Infer(source).ForInsertion(0);

        root.ContainerIsSingleLine.ShouldBeFalse();
        root.MemberOnOwnLine.ShouldBeTrue();
    }

    [Fact]
    public void An_empty_document_is_expanded_with_the_defaults()
    {
        var source = Bytes.Utf8("{}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.Compact.ShouldBeFalse();
        formatting.Profile.IndentUnit.ShouldBe("  ");
        var root = formatting.ForInsertion(0);
        root.MemberOnOwnLine.ShouldBeTrue();
        root.MemberIndent.ShouldBe("  ");
        root.ClosingIndent.ShouldBe(string.Empty);
    }

    [Fact]
    public void Single_line_empty_group_in_an_expanded_file_opens_for_its_first_child()
    {
        var source = Bytes.Utf8("{\n    \"a\": {\n        \"$value\": 1\n    },\n    \"g\": {}\n}\n");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"g\": {"));

        insertion.ContainerIsSingleLine.ShouldBeTrue();
        insertion.MemberOnOwnLine.ShouldBeTrue();
        insertion.MemberIndent.ShouldBe("        ");
        insertion.ClosingIndent.ShouldBe("    ");
        insertion.Newline.ShouldBe("\n");
        insertion.NameSeparator.ShouldBe(": ");
    }

    [Fact]
    public void Single_line_group_with_members_in_an_expanded_file_stays_on_one_line()
    {
        var source = Bytes.Utf8("{\n  \"t\": { \"$value\": 1,  \"$type\": \"number\" },\n  \"u\": {\"$value\": 2}\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        var t = formatting.ForInsertion(OffsetOf(source, "\"t\": {"));
        t.ContainerIsSingleLine.ShouldBeTrue();
        t.MemberOnOwnLine.ShouldBeFalse();
        t.InlineGap.ShouldBe("  ");

        // One member gives no gap of its own, so the document's gap is used.
        var u = formatting.ForInsertion(OffsetOf(source, "\"u\": {"));
        u.MemberOnOwnLine.ShouldBeFalse();
        u.InlineGap.ShouldBe("  ");
    }

    [Fact]
    public void With_no_inline_gap_in_the_file_a_spaced_colon_implies_a_spaced_comma()
    {
        var source = Bytes.Utf8("{\n  \"u\": {\"$value\": 2}\n}\n");

        DocumentFormatting.Infer(source).Profile.InlineGap.ShouldBe(" ");
    }

    [Fact]
    public void Nearest_sibling_indent_and_colon_win_over_the_file_default()
    {
        var source = Bytes.Utf8(
            "{\n  \"a\": {\n    \"x\": 1\n  },\n  \"b\": {\n        \"y\":1\n  },\n  \"c\": {\n    \"z\": 1\n  },\n  \"d\": {\n  }\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("  ");
        formatting.Profile.NameSeparator.ShouldBe(": ");

        var b = formatting.ForInsertion(OffsetOf(source, "\"b\": {"));
        b.MemberIndent.ShouldBe("        ");
        b.NameSeparator.ShouldBe(":");

        // An empty container has no sibling, so it falls back to its line's indent plus the document unit.
        var d = formatting.ForInsertion(OffsetOf(source, "\"d\": {"));
        d.ContainerIsSingleLine.ShouldBeFalse();
        d.MemberOnOwnLine.ShouldBeTrue();
        d.MemberIndent.ShouldBe("    ");
        d.ClosingIndent.ShouldBe("  ");
        d.NameSeparator.ShouldBe(": ");
    }

    [Fact]
    public void Comments_between_members_do_not_break_inference()
    {
        var source = Bytes.Utf8(
            "// header, with a comma\n{\n  // first, member\n  \"a\": 1,\n  /* block,\n     comment */\n  \"b\": 2, /* x */ \"c\": 3 // last, really\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("  ");
        formatting.Profile.TrailingCommas.ShouldBeFalse();
        var root = formatting.ForInsertion(OffsetOf(source, "{\n  //"));
        root.MemberIndent.ShouldBe("  ");
        root.TrailingCommas.ShouldBeFalse();
        root.Newline.ShouldBe("\n");
    }

    [Fact]
    public void Trailing_commas_are_inferred_per_container_and_for_the_document()
    {
        var source = Fixture.ReadBytes("comments-trailing-commas-lf.tokens.json");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.TrailingCommas.ShouldBeTrue();
        formatting.Profile.IndentUnit.ShouldBe("  ");
        formatting.ForInsertion(OffsetOf(source, "\"Enemy\": {")).TrailingCommas.ShouldBeTrue();
        formatting.ForInsertion(OffsetOf(source, "\"Speed\": {")).TrailingCommas.ShouldBeTrue();
        formatting.ForInsertion(OffsetOf(source, "\"Spread\": {")).TrailingCommas.ShouldBeFalse();
    }

    [Fact]
    public void An_empty_container_takes_the_documents_trailing_comma_style()
    {
        var source = Bytes.Utf8("{\n  \"a\": {\n    \"$value\": 1,\n  },\n  \"g\": {},\n}\n");

        DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"g\": {")).TrailingCommas.ShouldBeTrue();
    }

    [Fact]
    public void Array_insertion_copies_its_elements()
    {
        var source = Bytes.Utf8("{\n  \"a\": {\n    \"$value\": [\n       1,\n       2\n    ]\n  }\n}\n");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"$value\": ["));

        insertion.MemberIndent.ShouldBe("       ");
        insertion.ClosingIndent.ShouldBe("    ");
        insertion.MemberOnOwnLine.ShouldBeTrue();
    }

    [Fact]
    public void An_offset_that_is_not_a_container_start_throws()
    {
        var source = Bytes.Utf8("{\n  \"a\": 1\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        Should.Throw<ArgumentOutOfRangeException>(() => formatting.ForInsertion(1));
    }

    [Fact]
    public void Malformed_json_does_not_throw()
    {
        var source = Bytes.Utf8("{\n    \"a\": {\n        \"b\": 1\n    },\n    \"c\": ");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("    ");
        formatting.ForInsertion(OffsetOf(source, "\"a\": {")).MemberIndent.ShouldBe("        ");
    }

    [Fact]
    public void A_trailing_comma_tie_goes_to_the_earliest_container()
    {
        // Two containers with and two without; the root opens first and has one.
        var source = Bytes.Utf8("{\n  \"a\": [1],\n  \"b\": [2,],\n  \"c\": [3],\n}\n");

        DocumentFormatting.Infer(source).Profile.TrailingCommas.ShouldBeTrue();
    }

    [Fact]
    public void A_line_that_starts_inside_a_block_comment_has_no_indent_of_its_own()
    {
        var source = Bytes.Utf8("/* header\n   more */ {}\n");

        var root = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "*/ {"));

        root.MemberIndent.ShouldBe("  ");
        root.ClosingIndent.ShouldBe(string.Empty);
    }

    [Fact]
    public void A_container_opened_on_a_line_that_starts_inside_a_block_comment_casts_no_indent_vote()
    {
        var source = Bytes.Utf8("{\n  /* { \"x\": [ \n */ \"a\": {\n    // }, \"y\": 1\n    \"$value\": 1\n  }\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("  ");
        formatting.ForInsertion(0).MemberIndent.ShouldBe("  ");
    }

    [Fact]
    public void A_hugging_multi_line_container_is_written_expanded()
    {
        // "}, {": the array spans lines but no element starts its own line.
        var source = Bytes.Utf8("{\n  \"s\": {\n    \"$value\": [{\n      \"color\": \"#000\"\n    }, {\n      \"color\": \"#fff\"\n    }]\n  }\n}\n");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"$value\": ["));

        insertion.ContainerIsSingleLine.ShouldBeFalse();
        insertion.MemberOnOwnLine.ShouldBeTrue();
        insertion.MemberIndent.ShouldBe("      ");
        insertion.ClosingIndent.ShouldBe("    ");
    }

    [Fact]
    public void Objects_inside_a_composite_array_copy_their_neighbours()
    {
        var source = Bytes.Utf8(
            "{\n  \"s\": {\n    \"$type\": \"shadow\",\n    \"$value\": [\n      {},\n      {\n        \"color\": \"#000\"\n      }\n    ]\n  }\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        var empty = formatting.ForInsertion(OffsetOf(source, "      {"));
        empty.ContainerIsSingleLine.ShouldBeTrue();
        empty.MemberOnOwnLine.ShouldBeTrue();
        empty.MemberIndent.ShouldBe("        ");
        empty.ClosingIndent.ShouldBe("      ");

        var full = formatting.ForInsertion(OffsetOf(source, "{},\n      {"));
        full.ContainerIsSingleLine.ShouldBeFalse();
        full.MemberIndent.ShouldBe("        ");
        full.ClosingIndent.ShouldBe("      ");
        full.NameSeparator.ShouldBe(": ");
    }

    [Fact]
    public void A_single_line_value_object_stays_on_one_line()
    {
        var source = Bytes.Utf8("{\n  \"d\": {\n    \"$type\": \"dimension\",\n    \"$value\": { \"value\": 4, \"unit\": \"px\" }\n  }\n}\n");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"$value\": {"));

        insertion.ContainerIsSingleLine.ShouldBeTrue();
        insertion.MemberOnOwnLine.ShouldBeFalse();
        insertion.InlineGap.ShouldBe(" ");
        insertion.NameSeparator.ShouldBe(": ");
    }

    [Fact]
    public void Escapes_and_structural_characters_inside_names_and_strings_are_not_structure()
    {
        var source = Bytes.Utf8("{\n  \"a{\\\":b\\n\": {\n    \"$value\": \"x\\n{\\\":[\",\n    \"$description\":\"y\"\n  }\n}\n");

        var formatting = DocumentFormatting.Infer(source);

        formatting.Profile.IndentUnit.ShouldBe("  ");
        var token = formatting.ForInsertion(OffsetOf(source, "\\n\": {"));
        token.MemberIndent.ShouldBe("    ");
        token.NameSeparator.ShouldBe(":");
        token.ContainerIsSingleLine.ShouldBeFalse();
    }

    [Fact]
    public void A_closing_brace_on_its_last_members_line_takes_the_opening_lines_indent()
    {
        var source = Bytes.Utf8("{\n  \"a\": {\n    \"$value\": 1 }\n}\n");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"a\": {"));

        insertion.ContainerIsSingleLine.ShouldBeFalse();
        insertion.MemberIndent.ShouldBe("    ");
        insertion.ClosingIndent.ShouldBe("  ");
    }

    [Fact]
    public void A_nested_container_with_lone_cr_endings_keeps_them()
    {
        var source = Bytes.Utf8("{\r  \"a\": {\r    \"$value\": 1\r  }\r}\r");

        var insertion = DocumentFormatting.Infer(source).ForInsertion(OffsetOf(source, "\"a\": {"));

        insertion.Newline.ShouldBe("\r");
        insertion.MemberIndent.ShouldBe("    ");
        insertion.ClosingIndent.ShouldBe("  ");
    }

    [Fact]
    public void With_no_inline_gap_in_the_file_a_bare_colon_implies_a_bare_comma()
    {
        var source = Bytes.Utf8("{\n  \"u\":{\"$value\":2}\n}\n");

        DocumentFormatting.Infer(source).Profile.InlineGap.ShouldBe(string.Empty);
    }

    [Fact]
    public void Inference_allocates_a_small_multiple_of_the_input()
    {
#if NET
        var source = ExpandedDocument(3000);
        DocumentFormatting.Infer(source);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var formatting = DocumentFormatting.Infer(source);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        formatting.Profile.IndentUnit.ShouldBe("  ");
        allocated.ShouldBeLessThan(2L * source.Length, $"{allocated} bytes allocated for {source.Length} bytes of input");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

#if NET
    // Typical hand-written tokens: a group per hundred tokens, each token on several lines.
    private static byte[] ExpandedDocument(int tokens)
    {
        var json = new StringBuilder("{\n");
        for (var i = 0; i < tokens; i++)
        {
            if (i % 100 == 0)
            {
                json.Append(i == 0 ? string.Empty : "\n  },\n").Append("  \"group").Append(i / 100).Append("\": {\n    \"$type\": \"number\"");
            }

            json.Append(",\n    \"token").Append(i).Append("\": {\n      \"$value\": ").Append(i).Append(",\n      \"$description\": \"Token.\"\n    }");
        }

        json.Append("\n  }\n}\n");
        return Bytes.Utf8(json.ToString());
    }
#endif

    // The offset of the opening brace or bracket that ends the first occurrence of marker.
    private static int OffsetOf(byte[] source, string marker)
    {
        var text = Encoding.UTF8.GetString(source);
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        index.ShouldBeGreaterThanOrEqualTo(0, marker);
        var brace = text.LastIndexOfAny(['{', '['], index + marker.Length - 1, marker.Length);
        return Encoding.UTF8.GetByteCount(text.Substring(0, brace));
    }
}

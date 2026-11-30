using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// The UTF-8 BOM, <c>//</c> and <c>/* */</c> comments and trailing commas load and are kept byte for byte in
/// both modes (D-03, D-07). Comments and trailing commas are StrictOnly: nothing is reported by default, and
/// under <c>Strict</c> each one is a <see cref="TokenErrorKind.StrictJsonViolation"/> at Error severity.
/// </summary>
public sealed class LenientJsonTests
{
    private const string LineComment = "{\n  // tuned for the boss fight\n  \"Speed\": { \"$value\": 120, \"$type\": \"number\" }\n}\n";
    private const string BlockComment = "{\n  \"Speed\": { \"$value\": 120, /* px per second */ \"$type\": \"number\" }\n}\n";
    private const string ObjectTrailingComma = "{\n  \"Speed\": { \"$value\": 120, \"$type\": \"number\" },\n}\n";
    private const string ArrayTrailingComma = "{\"Ease\": {\"$type\": \"cubicBezier\", \"$value\": [0.5, 0, 1, 1,]}}";

    [Theory]
    [InlineData(LineComment)]
    [InlineData(BlockComment)]
    [InlineData(ObjectTrailingComma)]
    [InlineData(ArrayTrailingComma)]
    public void Lenient_mode_reports_nothing_and_keeps_the_bytes(string json)
    {
        var input = Bytes.Utf8(json);

        var document = TokenDocument.Load(input);

        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(input);
    }

    [Theory]
    [InlineData(LineComment, "", 2, 3)]
    [InlineData(BlockComment, "Speed", 2, 29)]
    [InlineData(ObjectTrailingComma, "", 2, 48)]
    [InlineData(ArrayTrailingComma, "Ease", 1, 58)]
    public void Strict_mode_reports_one_StrictJsonViolation_error_and_keeps_the_bytes(string json, string path, int line, int column)
    {
        var input = Bytes.Utf8(json);

        var document = LoadStrict(input);

        var error = document.Errors.ShouldHaveSingleItem();
        error.Kind.ShouldBe(TokenErrorKind.StrictJsonViolation);
        error.Severity.ShouldBe(TokenErrorSeverity.Error);
        error.Path.ShouldBe(path);
        error.Line.ShouldBe(line, "line");
        error.Column.ShouldBe(column, "column");
        error.Message.ShouldNotBeNullOrWhiteSpace();
        document.Source.ToArray().ShouldBe(input);
    }

    // The enclosing token or group's path where one exists (phase-02-read.md Decisions, F02.1); none outside the root.
    [Fact]
    public void Strict_violation_carries_the_path_of_the_innermost_enclosing_token_or_group()
    {
        var document = LoadStrict(Bytes.Utf8(
            "// before\n{\"g\": {\"h\": {/* c */}, \"t\": {\"$type\": \"shadow\", \"$value\": {\"x\": [1, /* c */ 2]}}}}\n/* after */"));

        Violations(document).Select(e => (e.Path, e.Line, e.Column)).ShouldBe(
        [
            ((string?)null, 1, 1),
            ("g.h", 2, 14),
            ("g.t", 2, 69),
            (null, 3, 1),
        ]);
    }

    [Fact]
    public void Strict_messages_name_the_comment_and_the_trailing_comma()
    {
        LoadStrict(Bytes.Utf8(LineComment)).Errors[0].Message.ShouldContain("comment", Case.Sensitive);
        LoadStrict(Bytes.Utf8(ObjectTrailingComma)).Errors[0].Message.ShouldContain("trailing comma", Case.Sensitive);
    }

    [Fact]
    public void Strict_column_counts_utf16_code_units_on_a_non_ascii_line()
    {
        // 13 bytes but 10 UTF-16 code units before the comment.
        var document = LoadStrict(Bytes.Utf8("{\"\u00E9\U0001F600\": 1 /* c */}"));

        ShouldHaveViolations(document, (1, 11));
    }

    [Fact]
    public void A_comma_inside_a_block_comment_is_not_a_trailing_comma()
    {
        var document = LoadStrict(Bytes.Utf8("{\"a\": [1, 2 /* a, b */]}"));

        ShouldHaveViolations(document, (1, 13));
    }

    [Fact]
    public void A_comma_inside_a_line_comment_is_not_a_trailing_comma()
    {
        var document = LoadStrict(Bytes.Utf8("{\"a\": 1 // x, y\n}"));

        ShouldHaveViolations(document, (1, 9));
    }

    [Fact]
    public void A_cr_ends_a_line_comment_and_the_trailing_comma_after_it_is_on_the_next_line()
    {
        var input = Bytes.Utf8("{\"a\": 12 // c\r,}");

        TokenDocument.Load(input).Errors.ShouldNotContain(e => e.Kind == TokenErrorKind.StrictJsonViolation);
        var strict = LoadStrict(input);

        ShouldHaveViolations(strict, (1, 10), (2, 1));
        var violations = Violations(strict);
        violations[0].Message.ShouldContain("comment", Case.Sensitive);
        violations[1].Message.ShouldContain("trailing comma", Case.Sensitive);
        strict.Source.ToArray().ShouldBe(input);
    }

    [Fact]
    public void A_trailing_comma_before_a_comment_reports_both_in_source_order()
    {
        ShouldHaveViolations(LoadStrict(Bytes.Utf8("{\"a\": [1, 2, /* c */ ]}")), (1, 12), (1, 14));
        ShouldHaveViolations(LoadStrict(Bytes.Utf8("{\"a\": 1, // c\n}")), (1, 8), (1, 10));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bom_is_kept_and_reports_nothing(bool strict)
    {
        var input = Bytes.Concat(Bytes.Hex("EF BB BF"), Bytes.Utf8("{\r\n  \"Speed\": { \"$value\": 1.50, \"$type\": \"number\" }\r\n}"));

        var document = TokenDocument.Load(input, new TokenLoadOptions { Strict = strict });

        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(input);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Leading_feff_in_a_string_is_kept_as_the_bom(bool strict)
    {
        var json = "\uFEFF{\"Speed\": {\"$value\": 1, \"$type\": \"number\"}}";

        var document = TokenDocument.Load(json, new TokenLoadOptions { Strict = strict });

        document.Errors.ShouldBeEmpty();
        document.Source.ToArray().ShouldBe(Bytes.Utf8(json));
        document.Source.Span[0].ShouldBe((byte)0xEF);
    }

    [Fact]
    public void Positions_after_a_bom_do_not_count_the_bom()
    {
        var document = LoadStrict(Bytes.Concat(Bytes.Hex("EF BB BF"), Bytes.Utf8("{\"a\": 1, }")));

        ShouldHaveViolations(document, (1, 8));
    }

    [Fact]
    public void Fixture_with_comments_and_trailing_commas_round_trips_in_both_modes()
    {
        const string Name = "comments-trailing-commas-lf.tokens.json";
        var input = Fixture.ReadBytes(Name);

        var lenient = TokenDocument.Load(Fixture.OpenRead(Name));
        var strict = TokenDocument.Load(Fixture.OpenRead(Name), new TokenLoadOptions { Strict = true });

        lenient.Errors.ShouldBeEmpty();
        lenient.Source.ToArray().ShouldBe(input);
        ShouldHaveViolations(strict, (1, 1), (5, 5), (6, 29), (7, 33), (7, 35), (8, 4));
        strict.Source.ToArray().ShouldBe(input);
    }

    private static TokenDocument LoadStrict(byte[] input) =>
        TokenDocument.Load(input, new TokenLoadOptions { Strict = true });

    // Only the comment and trailing-comma findings; a scalar member such as "a": 1 is also a note member (D-03),
    // which the tree reports with its group's path.
    private static void ShouldHaveViolations(TokenDocument document, params (int Line, int Column)[] expected)
    {
        document.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.StrictJsonViolation || e.Path != null);
        var violations = Violations(document);
        violations.ShouldAllBe(e => e.Severity == TokenErrorSeverity.Error);
        violations.Select(e => (e.Line, e.Column)).ToArray().ShouldBe(expected);
    }

    private static TokenError[] Violations(TokenDocument document) =>
        document.Errors.Where(e => e.Kind == TokenErrorKind.StrictJsonViolation).ToArray();
}

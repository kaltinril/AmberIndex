using System;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>typography</c> type (spec 9.8): a <c>fontFamily</c>, a <c>fontSize</c>, a <c>fontWeight</c>, a
/// <c>letterSpacing</c> and a <c>lineHeight</c> number, parsed by <see cref="TokenValueParsers.TryParseTypography"/>.
/// </summary>
public sealed class TypographyValueTests
{
    private const string Px16 = "{\"value\": 16, \"unit\": \"px\"}";
    private const string Px0 = "{\"value\": 0, \"unit\": \"px\"}";

    [Fact]
    public void Spec_example_58_heading_parses()
    {
        const string json = """
            {
              "fontFamily": "Roboto",
              "fontSize": {
                "value": 42,
                "unit": "px"
              },
              "fontWeight": 700,
              "letterSpacing": {
                "value": 0.1,
                "unit": "px"
              },
              "lineHeight": 1.2
            }
            """;

        Parse(json, out var typography).ShouldBe("True None");

        typography.FontFamily.ShouldBe(new TokenFontFamily("Roboto"));
        typography.FontSize.ShouldBe(new TokenDimension(42, TokenDimensionUnit.Px));
        typography.FontWeight.ShouldBe(new TokenFontWeight(700));
        typography.LetterSpacing.ShouldBe(new TokenDimension(0.1, TokenDimensionUnit.Px));
        typography.LineHeight.ShouldBe(1.2);
    }

    [Fact]
    public void Font_family_array_and_weight_keyword_parse()
    {
        Parse(Typography("[\"Inter\", \"sans-serif\"]", Px16, "\"semi-bold\"", Px0, "1.5"), out var typography).ShouldBe("True None");

        typography.FontFamily.Names.ShouldBe(["Inter", "sans-serif"]);
        (typography.FontWeight.Value, typography.FontWeight.Keyword).ShouldBe((600d, "semi-bold"));
    }

    [Fact]
    public void Font_family_string_equals_a_one_element_array()
    {
        Parse(Typography("\"Roboto\"", Px16, "400", Px0, "1"), out var single).ShouldBe("True None");
        Parse(Typography("[\"Roboto\"]", Px16, "400", Px0, "1"), out var array).ShouldBe("True None");

        (single == array, single.GetHashCode() == array.GetHashCode()).ShouldBe((true, true));
    }

    [Fact]
    public void Negative_letter_spacing_and_zero_line_height_are_accepted()
    {
        Parse(Typography("\"sans-serif\"", Px16, "400", "{\"value\": -0.5, \"unit\": \"px\"}", "0"), out var typography).ShouldBe("True None");

        (typography.LetterSpacing.Value, typography.LineHeight).ShouldBe((-0.5, 0d));
    }

    [Theory]
    [InlineData("{\"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"fontFamily\": \"a\", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"lineHeight\": 1}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"fontFamily\": [], \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 1001, \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1}", nameof(ValueParseError.OutOfRange))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": \"1.2\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1e400}", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": \"{line.height}x\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"Roboto\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[]", nameof(ValueParseError.WrongJsonKind))]
    public void Invalid_typography_is_rejected_with_the_reason(string json, string expected)
    {
        Parse(json, out _).ShouldBe("False " + expected);
    }

    [Fact]
    public void Members_are_checked_in_the_spec_order()
    {
        Parse("{\"lineHeight\": \"x\", \"fontWeight\": \"Bold\"}", out _).ShouldBe("False MissingProperty");
        Parse(Typography("\"a\"", Px16, "\"Bold\"", "1", "\"x\""), out _).ShouldBe("False InvalidKeyword");
    }

    [Fact]
    public void Spec_9_8_TypographyMissingLineHeightIsReported()
    {
        Parse("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + "}", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_8_TypographyFontFamilyNumberIsReported()
    {
        Parse(Typography("12", Px16, "400", Px0, "1"), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_8_TypographyFontSizeNumberIsReported()
    {
        Parse(Typography("\"a\"", "16", "400", Px0, "1"), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_8_TypographyFontWeightCaseVariantIsReported()
    {
        Parse(Typography("\"a\"", Px16, "\"Bold\"", Px0, "1"), out _).ShouldBe("False InvalidKeyword");
    }

    [Fact]
    public void Spec_9_8_TypographyLetterSpacingNumberIsReported()
    {
        Parse(Typography("\"a\"", Px16, "400", "0", "1"), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_8_TypographyLineHeightDimensionIsReported()
    {
        Parse(Typography("\"a\"", Px16, "400", Px0, Px16), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_2_CompositeWithExtraSubValueIsReported()
    {
        Parse("{\"fontFamily\": \"a\", \"fontSize\": " + Px16 + ", \"fontWeight\": 400, \"letterSpacing\": " + Px0 + ", \"lineHeight\": 1, \"textDecoration\": \"underline\"}", out _)
            .ShouldBe("True UnknownMember");
    }

    [Fact]
    public void Legacy_font_size_string_parses_with_the_warning()
    {
        Parse(Typography("\"a\"", "\"16px\"", "400", Px0, "1"), out var typography).ShouldBe("True LegacyStringForm");

        typography.FontSize.ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
    }

    [Fact]
    public void Constructor_rejects_what_no_file_can_hold()
    {
        var size = new TokenDimension(16, TokenDimensionUnit.Px);

        Should.Throw<ArgumentException>(() => new TokenTypography(default, size, new TokenFontWeight(400), default, 1)).ParamName.ShouldBe("fontFamily");
        Should.Throw<ArgumentException>(() => new TokenTypography(new TokenFontFamily("a"), size, default, default, 1)).ParamName.ShouldBe("fontWeight");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenTypography(new TokenFontFamily("a"), size, new TokenFontWeight(400), default, double.NaN)).ParamName.ShouldBe("lineHeight");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenTypography(new TokenFontFamily("a"), size, new TokenFontWeight(400), default, double.PositiveInfinity)).ParamName.ShouldBe("lineHeight");
    }

    [Fact]
    public void Equality_compares_every_member_as_written()
    {
        var typography = new TokenTypography(new TokenFontFamily("Roboto"), new TokenDimension(42, TokenDimensionUnit.Px), new TokenFontWeight(700), new TokenDimension(0.1, TokenDimensionUnit.Px), 1.2);

        (typography == new TokenTypography(typography.FontFamily, typography.FontSize, typography.FontWeight, typography.LetterSpacing, 1.2),
                typography.GetHashCode() == new TokenTypography(typography.FontFamily, typography.FontSize, typography.FontWeight, typography.LetterSpacing, 1.2).GetHashCode())
            .ShouldBe((true, true));
        (typography == new TokenTypography(typography.FontFamily, typography.FontSize, typography.FontWeight, typography.LetterSpacing, 1.25),
                typography == new TokenTypography(new TokenFontFamily("Roboto", "sans-serif"), typography.FontSize, typography.FontWeight, typography.LetterSpacing, 1.2),
                typography == new TokenTypography(typography.FontFamily, typography.FontSize, Bold(), typography.LetterSpacing, 1.2))
            .ShouldBe((false, false, false));
    }

    [Fact]
    public void ToString_gives_every_member()
    {
        new TokenTypography(new TokenFontFamily("Roboto", "sans-serif"), new TokenDimension(42, TokenDimensionUnit.Px), new TokenFontWeight(700), new TokenDimension(0.1, TokenDimensionUnit.Px), 1.2)
            .ToString().ShouldBe("700 42px/1.2 Roboto, sans-serif; letterSpacing 0.1px");
    }

    // The keyword form of 700, which is not equal to the number 700 (written-form equality).
    private static TokenFontWeight Bold()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"bold\"", "fontWeight"), out var bold, out _).ShouldBeTrue();
        return bold;
    }

    private static string Typography(string fontFamily, string fontSize, string fontWeight, string letterSpacing, string lineHeight) =>
        "{\"fontFamily\": " + fontFamily + ", \"fontSize\": " + fontSize + ", \"fontWeight\": " + fontWeight + ", \"letterSpacing\": " + letterSpacing + ", \"lineHeight\": " + lineHeight + "}";

    private static string Parse(string json, out TokenTypography typography) =>
        TokenValueParsers.TryParseTypography(RawValues.InFile(json, "typography"), out typography, out var error, out _) + " " + error;
}

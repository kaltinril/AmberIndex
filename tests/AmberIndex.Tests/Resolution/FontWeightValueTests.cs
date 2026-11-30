using System;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>fontWeight</c> type (spec 8.4): a number in [1, 1000] or one of the spec's case-sensitive names,
/// parsed by <see cref="TokenValueParsers.TryParseFontWeight"/>.
/// </summary>
public sealed class FontWeightValueTests
{
    [Theory]
    [InlineData("1", 1d)]
    [InlineData("1000", 1000d)]
    [InlineData("700", 700d)]
    [InlineData("450.5", 450.5d)]
    [InlineData("1e3", 1000d)]
    public void Number_in_range_parses_with_no_keyword(string json, double expected)
    {
        var ok = TokenValueParsers.TryParseFontWeight(RawValues.InFile(json, "fontWeight"), out var weight, out var error);

        (ok, error).ShouldBe((true, ValueParseError.None));
        (weight.Value, weight.Keyword).ShouldBe((expected, (string?)null));
    }

    [Theory]
    [InlineData("thin", 100d)]
    [InlineData("hairline", 100d)]
    [InlineData("extra-light", 200d)]
    [InlineData("ultra-light", 200d)]
    [InlineData("light", 300d)]
    [InlineData("normal", 400d)]
    [InlineData("regular", 400d)]
    [InlineData("book", 400d)]
    [InlineData("medium", 500d)]
    [InlineData("semi-bold", 600d)]
    [InlineData("demi-bold", 600d)]
    [InlineData("bold", 700d)]
    [InlineData("extra-bold", 800d)]
    [InlineData("ultra-bold", 800d)]
    [InlineData("black", 900d)]
    [InlineData("heavy", 900d)]
    [InlineData("extra-black", 950d)]
    [InlineData("ultra-black", 950d)]
    public void Each_name_in_the_spec_table_maps_to_its_number(string name, double expected)
    {
        var ok = TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"" + name + "\"", "fontWeight"), out var weight, out var error);

        (ok, error).ShouldBe((true, ValueParseError.None));
        (weight.Value, weight.Keyword).ShouldBe((expected, name));
    }

    [Fact]
    public void Escaped_name_is_compared_after_unescaping()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"b\\u006fld\"", "fontWeight"), out var weight, out _).ShouldBeTrue();

        (weight.Value, weight.Keyword).ShouldBe((700d, "bold"));
    }

    [Theory]
    [InlineData("0", nameof(ValueParseError.OutOfRange))]
    [InlineData("1001", nameof(ValueParseError.OutOfRange))]
    [InlineData("-1", nameof(ValueParseError.OutOfRange))]
    [InlineData("0.5", nameof(ValueParseError.OutOfRange))]
    [InlineData("1e400", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("\"BOLD\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"Bold\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"super-bold\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"semibold\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"700\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("true", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("null", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[700]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": 700}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"{font.weight.bold}\"", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("{\"$ref\": \"#/font/weight/bold\"}", nameof(ValueParseError.UnresolvedReference))]
    public void Invalid_font_weight_is_rejected_with_the_reason(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseFontWeight(RawValues.InFile(json, "fontWeight"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void Spec_8_4_FontWeightCaseVariantIsRejected()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"BOLD\"", "fontWeight"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.InvalidKeyword);
    }

    [Fact]
    public void Spec_8_4_FontWeightOutOfRangeIsRejected()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("1001", "fontWeight"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.OutOfRange);
    }

    [Fact]
    public void Name_and_number_with_the_same_weight_are_not_equal()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"bold\"", "fontWeight"), out var named, out _).ShouldBeTrue();

        (named == new TokenFontWeight(700), named != new TokenFontWeight(700), named.Equals((object)new TokenFontWeight(700))).ShouldBe((false, true, false));
    }

    [Fact]
    public void Two_names_for_the_same_weight_are_not_equal()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"black\"", "fontWeight"), out var black, out _).ShouldBeTrue();
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"heavy\"", "fontWeight"), out var heavy, out _).ShouldBeTrue();

        (black == heavy, black.Value == heavy.Value).ShouldBe((false, true));
    }

    [Fact]
    public void Same_name_or_same_number_is_equal_and_hashes_alike()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"bold\"", "fontWeight"), out var a, out _).ShouldBeTrue();
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"b\\u006fld\"", "fontWeight"), out var b, out _).ShouldBeTrue();

        (a == b, a.GetHashCode() == b.GetHashCode(), new TokenFontWeight(700) == new TokenFontWeight(700), new TokenFontWeight(700) == new TokenFontWeight(400))
            .ShouldBe((true, true, true, false));
    }

    [Fact]
    public void ToString_writes_the_name_when_there_is_one_else_the_number()
    {
        TokenValueParsers.TryParseFontWeight(RawValues.InFile("\"semi-bold\"", "fontWeight"), out var named, out _).ShouldBeTrue();

        (named.ToString(), new TokenFontWeight(450.5).ToString()).ShouldBe(("semi-bold", "450.5"));
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(1000.5d)]
    [InlineData(double.NaN)]
    public void Constructor_rejects_a_weight_outside_1_to_1000(double value)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenFontWeight(value)).ParamName.ShouldBe("value");
    }
}

using System;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>dimension</c> type (spec 8.2): an object with a numeric <c>value</c> and a <c>unit</c> of <c>px</c> or
/// <c>rem</c>, parsed from the exact raw text by <see cref="TokenValueParsers.TryParseDimension"/>.
/// </summary>
public sealed class DimensionValueTests
{
    [Theory]
    [InlineData("{\"value\": 16, \"unit\": \"px\"}", 16d, TokenDimensionUnit.Px)]
    [InlineData("{\"value\": 2, \"unit\": \"rem\"}", 2d, TokenDimensionUnit.Rem)]
    [InlineData("{\"unit\": \"rem\", \"value\": 0.5}", 0.5d, TokenDimensionUnit.Rem)]
    [InlineData("{\"value\": -4, \"unit\": \"px\"}", -4d, TokenDimensionUnit.Px)]
    [InlineData("{\"value\": 1e2, \"unit\": \"px\"}", 100d, TokenDimensionUnit.Px)]
    [InlineData("{\"value\": 0, \"unit\": \"px\"}", 0d, TokenDimensionUnit.Px)]
    [InlineData("{\"value\": 1, \"unit\": \"\\u0070x\"}", 1d, TokenDimensionUnit.Px)]
    public void Dimension_object_parses_to_value_and_unit(string json, double value, TokenDimensionUnit unit)
    {
        var ok = TokenValueParsers.TryParseDimension(RawValues.InFile(json, "dimension"), out var dimension, out var error);

        (ok, error.ToString()).ShouldBe((true, nameof(ValueParseError.None)));
        dimension.Value.ShouldBe(value);
        dimension.Unit.ShouldBe(unit);
    }

    [Theory]
    [InlineData("{\"value\": 0}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"unit\": \"px\"}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"value\": \"16\", \"unit\": \"px\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": null, \"unit\": \"px\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": [16], \"unit\": \"px\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": 16, \"unit\": 1}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("16", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[16, \"px\"]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("true", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("null", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": 16, \"unit\": \"em\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"value\": 16, \"unit\": \"PX\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"value\": 16, \"unit\": \"\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"value\": 1e400, \"unit\": \"px\"}", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("{\"value\": {\"$ref\": \"#/size/base/$value/value\"}, \"unit\": \"px\"}", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("\"{size.base}\"", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("{\"$ref\": \"#/size/base\"}", nameof(ValueParseError.UnresolvedReference))]
    public void Invalid_dimension_is_rejected_with_the_reason(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseDimension(RawValues.InFile(json, "dimension"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void Spec_8_2_1_ZeroWithoutUnitIsReported()
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile("{\"value\": 0}", "dimension"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.MissingProperty);
    }

    [Fact]
    public void Spec_8_2_DimensionWithEmUnitIsReported()
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile("{\"value\": 1, \"unit\": \"em\"}", "dimension"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.UnknownUnit);
    }

    [Fact]
    public void Spec_7_3_CurlyBraceInsideDimensionIsNotAReference()
    {
        var raw = RawValues.InFile("{\"value\": \"{size.base}\", \"unit\": \"px\"}", "dimension");

        TokenValueParsers.TryParseDimension(raw, out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.ReferenceNotAllowed);
    }

    [Fact]
    public void Spec_8_2_1_RemIsNotConvertedToPx()
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile("{\"value\": 1.5, \"unit\": \"rem\"}", "dimension"), out var dimension, out _).ShouldBeTrue();

        (dimension.Value, dimension.Unit).ShouldBe((1.5d, TokenDimensionUnit.Rem));
    }

    [Fact]
    public void A_missing_property_outranks_an_unknown_unit()
    {
        // MissingProperty is an error in every mode; UnknownUnit is only a Violation, so it must not hide it.
        TokenValueParsers.TryParseDimension(RawValues.InFile("{\"unit\": \"em\"}", "dimension"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.MissingProperty);
    }

    [Fact]
    public void Number_lexeme_is_correctly_rounded_and_the_raw_text_is_untouched()
    {
        const string json = "{\"value\": 1.50, \"unit\": \"px\"}";
        var raw = RawValues.InFile(json, "dimension");

        TokenValueParsers.TryParseDimension(raw, out var dimension, out _).ShouldBeTrue();

        dimension.Value.ShouldBe(1.5d);
        raw.GetRawText().ShouldBe(json);
    }

    [Fact]
    public void Number_halfway_between_two_doubles_rounds_to_even()
    {
        // 2^53 + 1 is exactly halfway between 2^53 and 2^53 + 2; round half to even gives 2^53.
        var raw = RawValues.InFile("{\"value\": 9007199254740993, \"unit\": \"px\"}", "dimension");

        TokenValueParsers.TryParseDimension(raw, out var dimension, out _).ShouldBeTrue();

        BitConverter.DoubleToInt64Bits(dimension.Value).ShouldBe(BitConverter.DoubleToInt64Bits(9007199254740992d));
    }

    [Fact]
    public void Negative_zero_keeps_its_sign()
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile("{\"value\": -0, \"unit\": \"px\"}", "dimension"), out var dimension, out _).ShouldBeTrue();

        BitConverter.DoubleToInt64Bits(dimension.Value).ShouldBe(BitConverter.DoubleToInt64Bits(-0d));
    }

    [Fact]
    public void Comments_and_trailing_commas_are_accepted()
    {
        var raw = RawValues.InFile("{ /* base */ \"value\": 16, // grid\n \"unit\": \"px\", }", "dimension");

        TokenValueParsers.TryParseDimension(raw, out var dimension, out var error).ShouldBeTrue();

        (dimension.Value, dimension.Unit, error).ShouldBe((16d, TokenDimensionUnit.Px, ValueParseError.None));
    }

    [Theory]
    [InlineData("{\"value\": 1, \"value\": 2, \"unit\": \"px\"}", 2d)]
    [InlineData("{\"value\": \"x\", \"unit\": \"px\", \"value\": 3}", 3d)]
    public void Duplicate_member_takes_the_last_occurrence(string json, double expected)
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile(json, "dimension"), out var dimension, out _).ShouldBeTrue();

        dimension.Value.ShouldBe(expected);
    }

    [Fact]
    public void A_later_bad_duplicate_wins_over_an_earlier_good_one()
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile("{\"value\": 1, \"unit\": \"px\", \"unit\": \"em\"}", "dimension"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.UnknownUnit);
    }

    [Fact]
    public void Unknown_member_is_ignored()
    {
        var raw = RawValues.InFile("{\"value\": 4, \"unit\": \"px\", \"note\": {\"a\": [1]}}", "dimension");

        TokenValueParsers.TryParseDimension(raw, out var dimension, out var error).ShouldBeTrue();

        (dimension.Value, error).ShouldBe((4d, ValueParseError.None));
    }

    [Theory]
    [InlineData("\"16px\"", 16d, TokenDimensionUnit.Px)]
    [InlineData("\"1.5rem\"", 1.5d, TokenDimensionUnit.Rem)]
    [InlineData("\"-2px\"", -2d, TokenDimensionUnit.Px)]
    [InlineData("\"0px\"", 0d, TokenDimensionUnit.Px)]
    public void Legacy_string_dimension_parses_with_a_warning(string json, double value, TokenDimensionUnit unit)
    {
        var ok = TokenValueParsers.TryParseDimension(RawValues.InFile(json, "dimension"), out var dimension, out var error);

        (ok, error).ShouldBe((true, ValueParseError.LegacyStringForm));
        (dimension.Value, dimension.Unit).ShouldBe((value, unit));
    }

    [Fact]
    public void Legacy_string_with_a_number_beyond_double_is_out_of_range()
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile("\"1e400px\"", "dimension"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.NumberOutOfRange);
    }

    [Theory]
    [InlineData("\"16em\"")]
    [InlineData("\"16\"")]
    [InlineData("\"px\"")]
    [InlineData("\".5rem\"")]
    [InlineData("\"16 px\"")]
    [InlineData("\"+16px\"")]
    [InlineData("\"16PX\"")]
    public void String_that_is_not_the_legacy_form_is_the_wrong_kind(string json)
    {
        TokenValueParsers.TryParseDimension(RawValues.InFile(json, "dimension"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.WrongJsonKind);
    }

    [Theory]
    [InlineData(16d, TokenDimensionUnit.Px, "16px")]
    [InlineData(1.5d, TokenDimensionUnit.Rem, "1.5rem")]
    [InlineData(0.1d, TokenDimensionUnit.Px, "0.1px")]
    [InlineData(-0d, TokenDimensionUnit.Px, "0px")]
    public void ToString_writes_the_shortest_number_and_the_unit(double value, TokenDimensionUnit unit, string expected)
    {
        new TokenDimension(value, unit).ToString().ShouldBe(expected);
    }

    [Fact]
    public void Equal_value_and_unit_are_equal_and_hash_alike()
    {
        var a = new TokenDimension(16, TokenDimensionUnit.Px);
        var b = new TokenDimension(16, TokenDimensionUnit.Px);

        (a == b, a != b, a.Equals((object)b), a.GetHashCode() == b.GetHashCode()).ShouldBe((true, false, true, true));
    }

    [Fact]
    public void Positive_and_negative_zero_are_equal_and_hash_alike()
    {
        var a = new TokenDimension(0d, TokenDimensionUnit.Px);
        var b = new TokenDimension(-0d, TokenDimensionUnit.Px);

        (a == b, a.GetHashCode() == b.GetHashCode()).ShouldBe((true, true));
    }

    [Fact]
    public void Different_unit_or_value_is_not_equal()
    {
        var px = new TokenDimension(16, TokenDimensionUnit.Px);

        (px == new TokenDimension(16, TokenDimensionUnit.Rem), px == new TokenDimension(15, TokenDimensionUnit.Px)).ShouldBe((false, false));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Constructor_rejects_a_value_JSON_cannot_hold(double value)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenDimension(value, TokenDimensionUnit.Px)).ParamName.ShouldBe("value");
    }

    [Fact]
    public void Constructor_rejects_an_undefined_unit()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenDimension(1, (TokenDimensionUnit)7)).ParamName.ShouldBe("unit");
    }

    [Theory]
    [InlineData(16d, TokenDimensionUnit.Px, 10d, 16d)]
    [InlineData(1.5d, TokenDimensionUnit.Rem, 16d, 24d)]
    [InlineData(2d, TokenDimensionUnit.Rem, 10d, 20d)]
    public void ToPixels_multiplies_rem_by_the_caller_supplied_base(double value, TokenDimensionUnit unit, double rootFontSize, double expected)
    {
        new TokenDimension(value, unit).ToPixels(rootFontSize).ShouldBe(expected);
    }

    [Theory]
    [InlineData(1e308, TokenDimensionUnit.Rem)]
    [InlineData(-1e308, TokenDimensionUnit.Rem)]
    public void ToPixels_throws_when_the_result_is_beyond_double(double value, TokenDimensionUnit unit)
    {
        Should.Throw<OverflowException>(() => new TokenDimension(value, unit).ToPixels(16));
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-16d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ToPixels_rejects_a_base_that_is_not_a_positive_finite_size(double rootFontSize)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenDimension(1, TokenDimensionUnit.Rem).ToPixels(rootFontSize)).ParamName.ShouldBe("rootFontSizePixels");
    }
}

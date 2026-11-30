using System;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>cubicBezier</c> type (spec 8.6): an array of four numbers <c>[P1x, P1y, P2x, P2y]</c> with x in [0, 1]
/// and y unbounded, parsed by <see cref="TokenValueParsers.TryParseCubicBezier"/>.
/// </summary>
public sealed class CubicBezierValueTests
{
    [Theory]
    [InlineData("[0.42, 0, 0.58, 1]", 0.42d, 0d, 0.58d, 1d)]
    [InlineData("[0.68, -0.55, 0.265, 1.55]", 0.68d, -0.55d, 0.265d, 1.55d)]
    [InlineData("[0, -1e6, 1, 1e6]", 0d, -1e6d, 1d, 1e6d)]
    public void Four_numbers_with_x_in_range_parse(string json, double x1, double y1, double x2, double y2)
    {
        var ok = TokenValueParsers.TryParseCubicBezier(RawValues.InFile(json, "cubicBezier"), out var curve, out var error);

        (ok, error).ShouldBe((true, ValueParseError.None));
        (curve.X1, curve.Y1, curve.X2, curve.Y2).ShouldBe((x1, y1, x2, y2));
    }

    [Theory]
    [InlineData("[1.5, 0, 0.58, 1]", nameof(ValueParseError.OutOfRange))]
    [InlineData("[-0.1, 0, 0.58, 1]", nameof(ValueParseError.OutOfRange))]
    [InlineData("[0.42, 0, 1.01, 1]", nameof(ValueParseError.OutOfRange))]
    [InlineData("[0.42, 0, 1]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("[0.42, 0, 0.58, 1, 0]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("[]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("[0.42, 0, 0.58, 1, \"x\"]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("[0.42, \"x\", 0.58, 1, 0]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[\"0.42\", \"0\", \"0.58\", \"1\"]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[0.42, null, 0.58, 1]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[\"{numbers.number}\", 0, 1, 1]", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("[{\"$ref\": \"#/n/$value\"}, 0, 1, 1]", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("[0.42, 1e400, 0.58, 1]", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("\"ease-in-out\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"x1\": 0.42}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("0.42", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"{easing.standard}\"", nameof(ValueParseError.UnresolvedReference))]
    public void Invalid_cubic_bezier_is_rejected_with_the_reason(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseCubicBezier(RawValues.InFile(json, "cubicBezier"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void Spec_8_6_CubicBezierXOutOfRangeIsReported()
    {
        TokenValueParsers.TryParseCubicBezier(RawValues.InFile("[1.5, 0, 0.58, 1]", "cubicBezier"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.OutOfRange);
    }

    [Fact]
    public void Equality_compares_all_four_coordinates()
    {
        var a = new TokenCubicBezier(0.42, 0, 0.58, 1);

        (a == new TokenCubicBezier(0.42, 0, 0.58, 1), a == new TokenCubicBezier(0.42, 0, 0.58, 1.1), a.GetHashCode() == new TokenCubicBezier(0.42, 0, 0.58, 1).GetHashCode())
            .ShouldBe((true, false, true));
    }

    [Fact]
    public void Negative_zero_coordinates_are_equal_and_hash_alike()
    {
        var positive = new TokenCubicBezier(0d, 0d, 0d, 0d);
        var negative = new TokenCubicBezier(-0d, -0d, -0d, -0d);

        (positive == negative, positive.GetHashCode() == negative.GetHashCode()).ShouldBe((true, true));
    }

    [Fact]
    public void ToString_lists_the_four_coordinates()
    {
        new TokenCubicBezier(0.42, 0, 0.58, 1).ToString().ShouldBe("[0.42, 0, 0.58, 1]");
    }

    [Fact]
    public void Constructor_rejects_x_outside_0_to_1_and_values_JSON_cannot_hold()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenCubicBezier(1.5, 0, 0.5, 1)).ParamName.ShouldBe("x1");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenCubicBezier(0.5, 0, -0.1, 1)).ParamName.ShouldBe("x2");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenCubicBezier(0.5, double.PositiveInfinity, 0.5, 1)).ParamName.ShouldBe("y1");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenCubicBezier(0.5, 0, 0.5, double.NaN)).ParamName.ShouldBe("y2");
    }
}

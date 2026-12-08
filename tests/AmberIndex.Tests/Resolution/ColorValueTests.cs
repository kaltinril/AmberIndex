using System;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>color</c> type (spec 8.1, DTCG Color Module 2025.10 section 4): <c>colorSpace</c>, three
/// <c>components</c> (numbers or <c>"none"</c>), optional <c>alpha</c> and optional 6-digit <c>hex</c> fallback,
/// parsed by <see cref="TokenValueParsers.TryParseColor"/>.
/// </summary>
public sealed class ColorValueTests
{
    [Fact]
    public void Srgb_color_with_alpha_and_hex_parses_every_member()
    {
        var raw = RawValues.InFile("{\"colorSpace\": \"srgb\", \"components\": [0.2, 0.4, 0.8], \"alpha\": 0.5, \"hex\": \"#3366CC\"}", "color");

        TokenValueParsers.TryParseColor(raw, out var color, out var error).ShouldBeTrue();

        error.ShouldBe(ValueParseError.None);
        (color.ColorSpace, color.Component0, color.Component1, color.Component2, color.Alpha, color.Hex)
            .ShouldBe((TokenColorSpace.Srgb, (double?)0.2, (double?)0.4, (double?)0.8, 0.5, "#3366CC"));
    }

    [Fact]
    public void Missing_alpha_is_one_and_missing_hex_is_null()
    {
        TokenValueParsers.TryParseColor(RawValues.InFile("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0.5]}", "color"), out var color, out _).ShouldBeTrue();

        (color.Alpha, color.Hex).ShouldBe((1d, (string?)null));
    }

    [Theory]
    [InlineData("srgb", TokenColorSpace.Srgb)]
    [InlineData("srgb-linear", TokenColorSpace.SrgbLinear)]
    [InlineData("hsl", TokenColorSpace.Hsl)]
    [InlineData("hwb", TokenColorSpace.Hwb)]
    [InlineData("lab", TokenColorSpace.Lab)]
    [InlineData("lch", TokenColorSpace.Lch)]
    [InlineData("oklab", TokenColorSpace.Oklab)]
    [InlineData("oklch", TokenColorSpace.Oklch)]
    [InlineData("display-p3", TokenColorSpace.DisplayP3)]
    [InlineData("a98-rgb", TokenColorSpace.A98Rgb)]
    [InlineData("prophoto-rgb", TokenColorSpace.ProphotoRgb)]
    [InlineData("rec2020", TokenColorSpace.Rec2020)]
    [InlineData("xyz-d65", TokenColorSpace.XyzD65)]
    [InlineData("xyz-d50", TokenColorSpace.XyzD50)]
    public void Every_color_space_of_the_color_module_parses(string name, TokenColorSpace expected)
    {
        var raw = RawValues.InFile("{\"colorSpace\": \"" + name + "\", \"components\": [0, 0, 0]}", "color");

        TokenValueParsers.TryParseColor(raw, out var color, out var error).ShouldBeTrue();

        (color.ColorSpace, error).ShouldBe((expected, ValueParseError.None));
    }

    [Fact]
    public void None_component_is_null()
    {
        TokenValueParsers.TryParseColor(RawValues.InFile("{\"colorSpace\": \"hsl\", \"components\": [\"none\", 0, 100]}", "color"), out var color, out _).ShouldBeTrue();

        (color.Component0, color.Component1, color.Component2).ShouldBe(((double?)null, (double?)0, (double?)100));
    }

    [Theory]
    [InlineData("srgb", "[1, 1, 1]")]
    [InlineData("srgb", "[0, 0, 0]")]
    [InlineData("hsl", "[359.999, 100, 0]")]
    [InlineData("hwb", "[0, 100, 100]")]
    [InlineData("lab", "[100, -200, 300]")]
    [InlineData("lch", "[0, 400, 359]")]
    [InlineData("oklab", "[1, -0.9, 0.9]")]
    [InlineData("oklch", "[0, 0.9, 0]")]
    [InlineData("xyz-d50", "[1, 1, 1]")]
    [InlineData("hsl", "[\"none\", \"none\", \"none\"]")]
    public void Component_at_the_edge_of_its_range_parses(string space, string components)
    {
        var raw = RawValues.InFile("{\"colorSpace\": \"" + space + "\", \"components\": " + components + "}", "color");

        TokenValueParsers.TryParseColor(raw, out _, out var error).ShouldBeTrue();

        error.ShouldBe(ValueParseError.None);
    }

    [Theory]
    [InlineData("srgb", "[0, 0, 2]")]
    [InlineData("srgb", "[-0.5, 0, 0]")]
    [InlineData("srgb-linear", "[0, 1.01, 0]")]
    [InlineData("display-p3", "[1.01, 0, 0]")]
    [InlineData("a98-rgb", "[0, 0, -0.01]")]
    [InlineData("prophoto-rgb", "[2, 0, 0]")]
    [InlineData("rec2020", "[0, 2, 0]")]
    [InlineData("xyz-d65", "[0, 0, 1.1]")]
    [InlineData("xyz-d50", "[-0.1, 0, 0]")]
    [InlineData("hsl", "[360, 50, 50]")]
    [InlineData("hsl", "[-1, 50, 50]")]
    [InlineData("hsl", "[180, 150, 50]")]
    [InlineData("hsl", "[180, 50, -10]")]
    [InlineData("hwb", "[120, 101, 0]")]
    [InlineData("hwb", "[120, 0, -1]")]
    [InlineData("lab", "[150, 0, 0]")]
    [InlineData("lab", "[-1, 0, 0]")]
    [InlineData("lch", "[50, -10, 180]")]
    [InlineData("lch", "[50, 10, 360]")]
    [InlineData("oklab", "[1.5, 0, 0]")]
    [InlineData("oklch", "[0.5, 0.1, 360]")]
    [InlineData("oklch", "[0.5, -0.1, 0]")]
    public void Component_outside_its_range_is_rejected(string space, string components)
    {
        var raw = RawValues.InFile("{\"colorSpace\": \"" + space + "\", \"components\": " + components + "}", "color");

        TokenValueParsers.TryParseColor(raw, out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.OutOfRange);
    }

    [Theory]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": 1.5}", nameof(ValueParseError.OutOfRange))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": -0.5}", nameof(ValueParseError.OutOfRange))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": \"none\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": \"{numbers.alpha}\"}", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": 1e400}", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": {\"red\": 1, \"green\": 0, \"blue\": 0}}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0]}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0, 1]}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": []}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"colorSpace\": \"hsl\", \"components\": [\"none\", \"not-a-number\", 50]}", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("{\"colorSpace\": \"hsl\", \"components\": [\"NONE\", 0, 50]}", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [true, 0, 0]}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [null, 0, 0]}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [\"{c.red}\", 0, 0]}", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/c/red/$value\"}, 0, 0]}", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/c/base/$value/components\"}}", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("{\"components\": [0, 0, 0]}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"colorSpace\": \"srgb\"}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"colorSpace\": \"cmyk\", \"components\": [0, 100, 100, 0]}", nameof(ValueParseError.UnknownColorSpace))]
    [InlineData("{\"colorSpace\": \"SRGB\", \"components\": [0, 0, 0]}", nameof(ValueParseError.UnknownColorSpace))]
    [InlineData("{\"colorSpace\": 1, \"components\": [0, 0, 0]}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"hex\": {\"$ref\": \"#/c/hex\"}}", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("{\"colorSpace\": \"cmyk\", \"components\": [0, 0, 0, 0], \"hex\": \"#f00\"}", nameof(ValueParseError.UnknownColorSpace))]
    [InlineData("{\"colorSpace\": \"srgb\", \"components\": [2, 0, 0], \"hex\": \"#f00\"}", nameof(ValueParseError.OutOfRange))]
    [InlineData("[1, 0, 0]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"red\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"#ff000\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"{color.brand}\"", nameof(ValueParseError.UnresolvedReference))]
    public void Invalid_color_is_rejected_with_the_reason(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseColor(RawValues.InFile(json, "color"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void A_malformed_components_member_outranks_an_unknown_color_space()
    {
        // Wrong-kind components are an error in every mode; an unknown color space is only a Violation.
        var raw = RawValues.InFile("{\"colorSpace\": \"cmyk\", \"components\": \"x\"}", "color");

        TokenValueParsers.TryParseColor(raw, out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.WrongJsonKind);
    }

    [Fact]
    public void Components_may_come_before_the_color_space()
    {
        TokenValueParsers.TryParseColor(RawValues.InFile("{\"components\": [360, 50, 50], \"colorSpace\": \"hsl\"}", "color"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.OutOfRange);
    }

    [Theory]
    [InlineData("16711680")]
    [InlineData("\"#f00\"")]
    [InlineData("\"#ff000080\"")]
    [InlineData("\"ff0000\"")]
    [InlineData("\"#gg0000\"")]
    [InlineData("\"{c.hex}\"")]
    [InlineData("null")]
    [InlineData("[\"#ff0000\"]")]
    public void Bad_hex_fallback_is_a_warning_and_the_color_parses_without_it(string hex)
    {
        var raw = RawValues.InFile("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0.5], \"alpha\": 0.5, \"hex\": " + hex + "}", "color");

        var ok = TokenValueParsers.TryParseColor(raw, out var color, out var error);

        (ok, error).ShouldBe((true, ValueParseError.InvalidHex));
        color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0.5, 0.5));
    }

    [Theory]
    [InlineData("{\"alpha\": 2, \"components\": \"x\", \"colorSpace\": \"srgb\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"alpha\": \"x\", \"components\": [0, 0], \"colorSpace\": \"srgb\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"components\": [0, 0], \"alpha\": 2, \"colorSpace\": \"srgb\"}", nameof(ValueParseError.OutOfRange))]
    [InlineData("{\"components\": [2, true, 0], \"colorSpace\": \"srgb\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"components\": [\"x\", true, 0], \"colorSpace\": \"srgb\"}", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("{\"alpha\": 2, \"colorSpace\": \"cmyk\", \"components\": [0, 0, 0, 0]}", nameof(ValueParseError.OutOfRange))]
    public void Several_problems_report_the_first_in_the_fixed_member_order(string json, string expected)
    {
        // Order: colorSpace, components, alpha, then the component count and ranges; an error beats a Violation.
        var ok = TokenValueParsers.TryParseColor(RawValues.InFile(json, "color"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void GetComponent_reads_each_position_and_ComponentCount_is_three()
    {
        var color = new TokenColor(TokenColorSpace.Hsl, 120, null, 50);

        (color.ComponentCount, color.GetComponent(0), color.GetComponent(1), color.GetComponent(2)).ShouldBe((3, (double?)120, (double?)null, (double?)50));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void GetComponent_rejects_a_position_the_space_does_not_have(int index)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenColor(TokenColorSpace.Srgb, 0, 0, 0).GetComponent(index)).ParamName.ShouldBe("index");
    }

    [Fact]
    public void Negative_zero_components_and_alpha_are_equal_and_hash_alike()
    {
        var positive = new TokenColor(TokenColorSpace.Lab, 0d, 0d, 0d, 0d);
        var negative = new TokenColor(TokenColorSpace.Lab, -0d, -0d, -0d, -0d);

        (positive == negative, positive.GetHashCode() == negative.GetHashCode()).ShouldBe((true, true));
    }

    [Fact]
    public void Hex_keeps_the_case_it_was_written_in()
    {
        TokenValueParsers.TryParseColor(RawValues.InFile("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0], \"hex\": \"#Ff0000\"}", "color"), out var color, out _).ShouldBeTrue();

        color.Hex.ShouldBe("#Ff0000");
    }

    [Theory]
    [InlineData("\"#ff0000\"", 1d, 0d, 0d, 1d, "HexString")]
    [InlineData("\"#FF8000\"", 1d, 128d / 255, 0d, 1d, "HexString")]
    [InlineData("\"#ff000080\"", 1d, 0d, 0d, 128d / 255, "HexString")]
    [InlineData("\"#f00\"", 1d, 0d, 0d, 1d, "LegacyStringForm")]
    [InlineData("\"#f008\"", 1d, 0d, 0d, 136d / 255, "LegacyStringForm")]
    public void Legacy_hex_string_color_parses_as_srgb_with_a_warning(string json, double red, double green, double blue, double alpha, string expected)
    {
        var ok = TokenValueParsers.TryParseColor(RawValues.InFile(json, "color"), out var color, out var error);

        (ok, error.ToString()).ShouldBe((true, expected));
        (color.ColorSpace, color.Component0, color.Component1, color.Component2, color.Alpha, color.Hex)
            .ShouldBe((TokenColorSpace.Srgb, (double?)red, (double?)green, (double?)blue, alpha, (string?)null));
    }

    [Fact]
    public void Constructor_holds_what_it_was_given()
    {
        var color = new TokenColor(TokenColorSpace.Oklch, 0.7, null, 328.363, 0.25, "#ff00ff");

        (color.ColorSpace, color.Component0, color.Component1, color.Component2, color.Alpha, color.Hex)
            .ShouldBe((TokenColorSpace.Oklch, (double?)0.7, (double?)null, (double?)328.363, 0.25, "#ff00ff"));
    }

    [Fact]
    public void Constructor_alpha_defaults_to_one_and_hex_to_null()
    {
        var color = new TokenColor(TokenColorSpace.Srgb, 1, 0, 0);

        (color.Alpha, color.Hex).ShouldBe((1d, (string?)null));
    }

    [Fact]
    public void Constructor_rejects_values_the_color_module_rules_out()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenColor(TokenColorSpace.Srgb, 2, 0, 0)).ParamName.ShouldBe("component0");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenColor(TokenColorSpace.Hsl, 0, 0, 101)).ParamName.ShouldBe("component2");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenColor(TokenColorSpace.Srgb, 0, double.NaN, 0)).ParamName.ShouldBe("component1");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 1.5)).ParamName.ShouldBe("alpha");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenColor((TokenColorSpace)99, 0, 0, 0)).ParamName.ShouldBe("colorSpace");
        Should.Throw<ArgumentException>(() => new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 1, "#f00")).ParamName.ShouldBe("hex");
    }

    [Fact]
    public void Equality_compares_every_member_and_none_equals_only_none()
    {
        var a = new TokenColor(TokenColorSpace.Hsl, null, 0, 100, 1, "#ffffff");

        (a == new TokenColor(TokenColorSpace.Hsl, null, 0, 100, 1, "#ffffff"),
         a == new TokenColor(TokenColorSpace.Hsl, 0, 0, 100, 1, "#ffffff"),
         a == new TokenColor(TokenColorSpace.Hsl, null, 0, 100, 1, "#FFFFFF"),
         a == new TokenColor(TokenColorSpace.Hsl, null, 0, 100, 0.5, "#ffffff"),
         a == new TokenColor(TokenColorSpace.Hwb, null, 0, 100, 1, "#ffffff"),
         a.GetHashCode() == new TokenColor(TokenColorSpace.Hsl, null, 0, 100, 1, "#ffffff").GetHashCode())
            .ShouldBe((true, false, false, false, false, true));
    }

    [Fact]
    public void Legacy_hex_and_the_equivalent_object_are_equal()
    {
        TokenValueParsers.TryParseColor(RawValues.InFile("\"#ff0000\"", "color"), out var legacy, out _).ShouldBeTrue();

        legacy.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
    }

    [Theory]
    [InlineData(TokenColorSpace.Srgb, 1d, 0d, 0.5d, 1d, null, "srgb(1 0 0.5)")]
    [InlineData(TokenColorSpace.DisplayP3, 1d, 0.5d, 0d, 0.25d, null, "display-p3(1 0.5 0 / 0.25)")]
    [InlineData(TokenColorSpace.Hsl, null, 0d, 100d, 1d, "#ffffff", "hsl(none 0 100) #ffffff")]
    public void ToString_shows_the_space_components_alpha_and_hex(TokenColorSpace space, double? c0, double? c1, double? c2, double alpha, string? hex, string expected)
    {
        new TokenColor(space, c0, c1, c2, alpha, hex).ToString().ShouldBe(expected);
    }
}

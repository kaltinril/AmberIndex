using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>border</c> type (spec 9.4): a <c>color</c>, a <c>width</c> dimension and a <c>style</c> stroke style,
/// parsed by <see cref="TokenValueParsers.TryParseBorder"/>.
/// </summary>
public sealed class BorderValueTests
{
    private const string Black = "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}";
    private const string OnePx = "{\"value\": 1, \"unit\": \"px\"}";

    [Fact]
    public void Spec_example_52_heavy_border_parses()
    {
        const string json = """
            {
              "color": {
                "colorSpace": "srgb",
                "components": [0.218, 0.218, 0.218]
              },
              "width": {
                "value": 3,
                "unit": "px"
              },
              "style": "solid"
            }
            """;

        Parse(json, out var border).ShouldBe("True None");

        border.Color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 0.218, 0.218, 0.218));
        border.Width.ShouldBe(new TokenDimension(3, TokenDimensionUnit.Px));
        border.Style.ShouldBe(new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid));
    }

    [Fact]
    public void Style_may_be_the_object_form()
    {
        Parse(Border(Black, OnePx, "{\"dashArray\": [{\"value\": 0.5, \"unit\": \"rem\"}, {\"value\": 0.25, \"unit\": \"rem\"}], \"lineCap\": \"round\"}"), out var border)
            .ShouldBe("True None");

        border.Style.ShouldBe(new TokenStrokeStyle([new TokenDimension(0.5, TokenDimensionUnit.Rem), new TokenDimension(0.25, TokenDimensionUnit.Rem)], TokenLineCap.Round));
    }

    [Theory]
    [InlineData("{\"width\": " + OnePx + ", \"style\": \"solid\"}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"style\": \"solid\"}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"width\": " + OnePx + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": \"red\", \"width\": " + OnePx + ", \"style\": \"solid\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": " + Black + ", \"width\": 1, \"style\": \"solid\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": " + Black + ", \"width\": " + OnePx + ", \"style\": 1}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": " + Black + ", \"width\": " + OnePx + ", \"style\": \"wavy\"}", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("{\"color\": {\"colorSpace\": \"cmyk\", \"components\": [0, 0, 0, 1]}, \"width\": " + OnePx + ", \"style\": \"solid\"}", nameof(ValueParseError.UnknownColorSpace))]
    [InlineData("{\"color\": " + Black + ", \"width\": {\"value\": 1, \"unit\": \"em\"}, \"style\": \"solid\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("\"solid\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("null", nameof(ValueParseError.WrongJsonKind))]
    public void Invalid_border_is_rejected_with_the_reason(string json, string expected)
    {
        Parse(json, out _).ShouldBe("False " + expected);
    }

    [Fact]
    public void Members_are_checked_in_the_spec_order_color_width_style()
    {
        Parse("{\"style\": \"wavy\", \"width\": 1}", out _).ShouldBe("False MissingProperty");
        Parse("{\"style\": \"wavy\", \"width\": 1, \"color\": " + Black + "}", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Error_class_reason_replaces_a_violation_class_one()
    {
        Parse(Border(Black, "{\"value\": 1, \"unit\": \"em\"}", "\"wavy\""), out _).ShouldBe("False InvalidKeyword");
    }

    [Fact]
    public void Legacy_hex_color_parses_with_the_warning()
    {
        Parse(Border("\"#f00\"", OnePx, "\"solid\""), out var border).ShouldBe("True LegacyStringForm");

        border.Color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
    }

    [Fact]
    public void Bad_hex_fallback_inside_the_color_is_still_only_a_warning()
    {
        Parse(Border("{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"hex\": \"#000\"}", OnePx, "\"solid\""), out var border).ShouldBe("True InvalidHex");

        border.Color.Hex.ShouldBeNull();
    }

    [Fact]
    public void First_warning_in_member_order_wins_over_an_extra_member()
    {
        Parse("{\"extra\": 1, \"color\": \"#f00\", \"width\": " + OnePx + ", \"style\": \"solid\"}", out _).ShouldBe("True LegacyStringForm");
    }

    // A "#rrggbb" color is reported only under Strict, so it never hides another warning.
    [Fact]
    public void A_hex_string_color_gives_way_to_any_other_warning()
    {
        Parse(Border("\"#ff0000\"", OnePx, "\"solid\""), out var border).ShouldBe("True HexString");
        Parse("{\"extra\": 1, \"color\": \"#ff0000\", \"width\": " + OnePx + ", \"style\": \"solid\"}", out _).ShouldBe("True UnknownMember");
        border.Color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
    }

    [Fact]
    public void Spec_9_2_CompositeWithExtraSubValueIsReported()
    {
        Parse("{\"color\": " + Black + ", \"width\": " + OnePx + ", \"style\": \"solid\", \"radius\": " + OnePx + "}", out var border).ShouldBe("True UnknownMember");

        border.Width.ShouldBe(new TokenDimension(1, TokenDimensionUnit.Px));
    }

    [Fact]
    public void Duplicate_member_is_read_last_one_wins()
    {
        Parse("{\"color\": " + Black + ", \"width\": 1, \"width\": " + OnePx + ", \"style\": \"solid\"}", out var border).ShouldBe("True None");

        border.Width.ShouldBe(new TokenDimension(1, TokenDimensionUnit.Px));
    }

    [Fact]
    public void Spec_9_4_BorderMissingStyleIsReported()
    {
        Parse("{\"color\": " + Black + ", \"width\": " + OnePx + "}", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_4_BorderWidthNumberIsReported()
    {
        Parse(Border(Black, "3", "\"solid\""), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_4_BorderStyleUnknownKeywordIsReported()
    {
        Parse(Border(Black, OnePx, "\"wavy\""), out _).ShouldBe("False InvalidKeyword");
    }

    [Fact]
    public void Equality_compares_every_member()
    {
        var border = new TokenBorder(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0), new TokenDimension(1, TokenDimensionUnit.Px), new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid));

        (border == new TokenBorder(border.Color, border.Width, border.Style), border.GetHashCode() == new TokenBorder(border.Color, border.Width, border.Style).GetHashCode())
            .ShouldBe((true, true));
        (border == new TokenBorder(border.Color, new TokenDimension(1, TokenDimensionUnit.Rem), border.Style),
                border == new TokenBorder(border.Color, border.Width, new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed)),
                border == new TokenBorder(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 0.5), border.Width, border.Style))
            .ShouldBe((false, false, false));
    }

    [Fact]
    public void ToString_gives_width_style_and_color()
    {
        new TokenBorder(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0), new TokenDimension(3, TokenDimensionUnit.Px), new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid))
            .ToString().ShouldBe("3px solid srgb(0 0 0)");
    }

    private static string Border(string color, string width, string style) =>
        "{\"color\": " + color + ", \"width\": " + width + ", \"style\": " + style + "}";

    private static string Parse(string json, out TokenBorder border) =>
        TokenValueParsers.TryParseBorder(RawValues.InFile(json, "border"), out border, out var error, out _) + " " + error;
}

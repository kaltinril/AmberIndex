using System;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.3, T10.3.3: a color converts to 8-bit sRGB channels for game use, each sRGB channel and the alpha times 255
/// rounded to the nearest byte (halves away from zero, the same on every target), a <c>none</c> component read as 0
/// (CSS Color 4, missing components in a conversion). <c>srgb</c>, <c>srgb-linear</c> and <c>hsl</c> convert; each is
/// always inside the sRGB gamut, its components checked to the Color Module 4.2 ranges, so nothing is clipped. Every
/// other space reports no conversion: spaces wider than sRGB wait for the owner's gamut rule. Reference values are the
/// CSS Color 4 sample code's results and CSS named colors; the tolerance is exact, to the byte.
/// </summary>
public sealed class ColorConversionTests
{
    [Theory]
    [InlineData(1, 0, 0, 1, 255, 0, 0, 255)]
    [InlineData(0.2, 0.4, 0.6, 0.5, 51, 102, 153, 128)]
    [InlineData(0.5, 0.25, 0.75, 0, 128, 64, 191, 0)]
    [InlineData(0.002, 0.998, 0.0019, 1, 1, 254, 0, 255)]
    public void An_srgb_color_converts_to_bytes(double r, double g, double b, double a, int red, int green, int blue, int alpha)
    {
        new TokenColor(TokenColorSpace.Srgb, r, g, b, a).TryToSrgbBytes(out var r8, out var g8, out var b8, out var a8).ShouldBeTrue();

        ((int)r8, (int)g8, (int)b8, (int)a8).ShouldBe((red, green, blue, alpha));
    }

    [Fact]
    public void A_none_component_converts_as_0()
    {
        new TokenColor(TokenColorSpace.Srgb, null, 1, null).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((0, 255, 0, 255));
        default(TokenColor).TryToSrgbBytes(out r, out g, out b, out a).ShouldBeTrue();
        ((int)r, (int)g, (int)b, (int)a).ShouldBe((0, 0, 0, 0));
    }

    [Theory]
    [InlineData(TokenColorSpace.Hwb)]
    [InlineData(TokenColorSpace.DisplayP3)]
    [InlineData(TokenColorSpace.Oklch)]
    [InlineData(TokenColorSpace.XyzD65)]
    public void Another_space_has_no_conversion_yet(TokenColorSpace space)
    {
        new TokenColor(space, 0.5, 0.1, 0.5).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeFalse();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((0, 0, 0, 0));
    }

    // CSS Color 4 gam_sRGB of each linear value (0.5 is 0.7353569830524495, 0.18 is 0.46135612950044164), then times 255.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.001, 3)]
    [InlineData(0.0031308, 10)]
    [InlineData(0.18, 118)]
    [InlineData(0.5, 188)]
    [InlineData(1, 255)]
    public void An_srgb_linear_color_converts_to_bytes(double linear, int expected)
    {
        new TokenColor(TokenColorSpace.SrgbLinear, linear, null, 1, 0.5).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((expected, 0, 255, 128));
    }

    [Fact]
    public void Every_8_bit_srgb_value_survives_a_trip_through_srgb_linear()
    {
        for (var value = 0; value <= 255; value++)
        {
            var linear = Linearize(value / 255.0);

            new TokenColor(TokenColorSpace.SrgbLinear, linear, linear, linear).TryToSrgbBytes(out var r, out _, out _, out _).ShouldBeTrue();

            ((int)r).ShouldBe(value, $"linear {linear}");
        }
    }

    // The conversion avoids Math.Pow so every target rounds alike; away from a tie it agrees with the textbook formula.
    [Fact]
    public void An_srgb_linear_conversion_matches_the_css_color_4_formula_away_from_ties()
    {
        for (var i = 0; i <= 100_000; i++)
        {
            var linear = i / 100_000.0;
            var encoded = (linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055) * 255;
            if (Math.Abs(encoded - Math.Floor(encoded) - 0.5) < 1e-9)
            {
                continue;
            }

            new TokenColor(TokenColorSpace.SrgbLinear, linear, 0, 0).TryToSrgbBytes(out var r, out _, out _, out _).ShouldBeTrue();

            ((int)r).ShouldBe((int)Math.Round(encoded, MidpointRounding.AwayFromZero), $"linear {linear}");
        }
    }

    // CSS named colors and the CSS Color 4 hslToRgb sample code: red, lime, blue, green (#008000, an exact half rounded
    // up), an orange whose green is a half, rebeccapurple (#663399), a gray, white with a none hue, and a hue just under 360.
    [Theory]
    [InlineData(0d, 100, 50, 255, 0, 0)]
    [InlineData(120d, 100, 50, 0, 255, 0)]
    [InlineData(240d, 100, 50, 0, 0, 255)]
    [InlineData(120d, 100, 25, 0, 128, 0)]
    [InlineData(30d, 100, 50, 255, 128, 0)]
    [InlineData(270d, 50, 40, 102, 51, 153)]
    [InlineData(200d, 0, 50, 128, 128, 128)]
    [InlineData(null, 0, 100, 255, 255, 255)]
    [InlineData(359.9, 100, 50, 255, 0, 0)]
    public void An_hsl_color_converts_to_bytes(double? hue, double saturation, double lightness, int red, int green, int blue)
    {
        new TokenColor(TokenColorSpace.Hsl, hue, saturation, lightness, 0.2).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((red, green, blue, 51));
    }

    [Fact]
    public void An_hsl_color_with_none_saturation_or_lightness_reads_them_as_0()
    {
        new TokenColor(TokenColorSpace.Hsl, 0, null, 50).TryToSrgbBytes(out var r, out var g, out var b, out _).ShouldBeTrue();
        ((int)r, (int)g, (int)b).ShouldBe((128, 128, 128));

        new TokenColor(TokenColorSpace.Hsl, 0, 100, null).TryToSrgbBytes(out r, out g, out b, out _).ShouldBeTrue();
        ((int)r, (int)g, (int)b).ShouldBe((0, 0, 0));
    }

    // A pre-2025.10 hex string reads as srgb with each channel the byte over 255 (A27), so the conversion must give the byte back.
    [Fact]
    public void Every_hex_byte_survives_a_trip_through_srgb()
    {
        for (var value = 0; value <= 255; value++)
        {
            new TokenColor(TokenColorSpace.Srgb, value / 255.0, 0, 0, value / 255.0).TryToSrgbBytes(out var r, out _, out _, out var a).ShouldBeTrue();

            ((int)r, (int)a).ShouldBe((value, value));
        }
    }

    [Fact]
    public void A_color_token_converts_through_the_set()
    {
        var set = Set("""{"brand": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0.5, 0], "alpha": 1, "hex": "#ff8000"}}}""");

        set.GetColor("brand").TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((255, 128, 0, 255));
    }

    private static double Linearize(double encoded) =>
        encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4);
}

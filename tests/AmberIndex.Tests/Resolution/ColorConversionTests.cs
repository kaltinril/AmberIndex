using System;
using AmberIndex.Internal.Values;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.3, T10.3.3: a color converts to 8-bit sRGB channels for game use, each sRGB channel and the alpha times 255
/// rounded to the nearest byte (halves away from zero, the same on every target), a <c>none</c> component read as 0
/// (CSS Color 4, missing components in a conversion). Every Color Module space converts. <c>srgb</c>,
/// <c>srgb-linear</c>, <c>hsl</c> and <c>hwb</c> are always inside the sRGB gamut for components in their Color Module
/// 4.2 ranges; every other space converts through the CSS Color 4 matrices, and a color outside the sRGB gamut is
/// mapped by CSS Color 4's binary search on OKLCh chroma with local MINDE (14.2.2: deltaEOK, a JND of 0.02, clipped
/// when within it). Reference values are CSS Color 4's sample code and pseudo-code, CSS named colors and published
/// forms of sRGB red; the tolerance is exact, to the byte, and no case sits within 0.001 of a rounding tie.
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

    [Fact]
    public void Every_color_space_converts()
    {
        for (var space = TokenColorSpace.Srgb; space <= TokenColorSpace.XyzD50; space++)
        {
            new TokenColor(space, 0.5, 0.1, 0.5).TryToSrgbBytes(out _, out _, out _, out var a).ShouldBeTrue(space.ToString());
            ((int)a).ShouldBe(255);
        }
    }

    // sRGB red as CSS Color 4 and its sample code give it in other spaces (6 significant digits).
    [Theory]
    [InlineData(TokenColorSpace.DisplayP3, 0.917488, 0.200287, 0.138561)]
    [InlineData(TokenColorSpace.XyzD65, 0.4123908, 0.2126390, 0.0193308)]
    [InlineData(TokenColorSpace.Lab, 54.2905, 80.8049, 69.891)]
    [InlineData(TokenColorSpace.Lch, 54.2905, 106.8390, 40.8526)]
    [InlineData(TokenColorSpace.Oklab, 0.627955, 0.224863, 0.125846)]
    [InlineData(TokenColorSpace.Oklch, 0.627955, 0.257683, 29.2339)]
    public void A_published_form_of_srgb_red_converts_to_red(TokenColorSpace space, double c0, double c1, double c2)
    {
        new TokenColor(space, c0, c1, c2).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((255, 0, 0, 255));
    }

    // Expected bytes from CSS Color 4's sample conversions (conversions.js) and its binary-search gamut-mapping
    // pseudo-code (14.2.2), run in double precision. Display P3 yellow, the spec's 14.1.3 example, stops at a deltaEOK
    // within one JND of its clip (local MINDE), at srgb(0.99623 0.99901 0), not at the example's chroma-only result.
    [Theory]
    [InlineData(TokenColorSpace.DisplayP3, 1, 1, 0, 254, 255, 0)]
    [InlineData(TokenColorSpace.DisplayP3, 1, 0, 0, 255, 11, 12)]
    [InlineData(TokenColorSpace.DisplayP3, 0, 1, 0, 0, 251, 41)]
    [InlineData(TokenColorSpace.DisplayP3, 0.2, 0.4, 0.6, 27, 104, 157)]
    [InlineData(TokenColorSpace.DisplayP3, 0.9, 0.2, 0.1, 250, 5, 0)]
    [InlineData(TokenColorSpace.A98Rgb, 1, 0, 0, 255, 90, 72)]
    [InlineData(TokenColorSpace.A98Rgb, 0, 1, 0, 0, 236, 104)]
    [InlineData(TokenColorSpace.A98Rgb, 0.3, 0.6, 0.2, 0, 154, 34)]
    [InlineData(TokenColorSpace.A98Rgb, 0.5, 0.5, 0.5, 129, 129, 129)]
    [InlineData(TokenColorSpace.ProphotoRgb, 1, 0, 0, 255, 85, 102)]
    [InlineData(TokenColorSpace.ProphotoRgb, 0, 0, 1, 0, 33, 35)]
    [InlineData(TokenColorSpace.ProphotoRgb, 0.4, 0.3, 0.2, 147, 88, 60)]
    [InlineData(TokenColorSpace.ProphotoRgb, 0.01, 0.02, 0.03, 0, 5, 7)]
    [InlineData(TokenColorSpace.Rec2020, 1, 0, 0, 255, 73, 79)]
    [InlineData(TokenColorSpace.Rec2020, 0, 1, 0, 0, 242, 114)]
    [InlineData(TokenColorSpace.Rec2020, 0.5, 0.4, 0.3, 136, 90, 62)]
    [InlineData(TokenColorSpace.XyzD65, 0.2, 0.3, 0.4, 0, 167, 164)]
    [InlineData(TokenColorSpace.XyzD65, 0.95, 1, 1, 255, 255, 244)]
    [InlineData(TokenColorSpace.XyzD65, 0.5, 0.2, 0.9, 228, 0, 234)]
    [InlineData(TokenColorSpace.XyzD50, 0.3, 0.3, 0.2, 161, 146, 133)]
    [InlineData(TokenColorSpace.XyzD50, 0.1, 0.5, 0.1, 0, 209, 130)]
    [InlineData(TokenColorSpace.Lab, 50, 30, 40, 176, 97, 51)]
    [InlineData(TokenColorSpace.Lab, 90, -60, 80, 130, 254, 36)]
    [InlineData(TokenColorSpace.Lab, 20, 100, -100, 92, 0, 170)]
    [InlineData(TokenColorSpace.Lab, 0.5, 0, 0, 2, 2, 2)]
    [InlineData(TokenColorSpace.Lch, 50, 30, 40, 162, 103, 87)]
    [InlineData(TokenColorSpace.Lch, 70, 120, 300, 179, 170, 255)]
    [InlineData(TokenColorSpace.Lch, 40, 0, 0, 94, 94, 94)]
    [InlineData(TokenColorSpace.Oklab, 0.6, 0.1, -0.1, 159, 99, 186)]
    [InlineData(TokenColorSpace.Oklab, 0.9, -0.3, 0.2, 79, 255, 114)]
    [InlineData(TokenColorSpace.Oklch, 0.7, 0.1, 200, 64, 177, 183)]
    [InlineData(TokenColorSpace.Oklch, 0.65, 0.3, 30, 255, 19, 0)]
    [InlineData(TokenColorSpace.Oklch, 0.5, 0.4, 145, 0, 124, 0)]
    [InlineData(TokenColorSpace.Oklch, 0.8, 0.37, 90, 235, 182, 0)]
    [InlineData(TokenColorSpace.Hwb, 200, 15, 25, 38, 140, 191)]
    [InlineData(TokenColorSpace.Hwb, 60, 33, 5, 242, 242, 84)]
    [InlineData(TokenColorSpace.Hwb, 300, 70, 50, 149, 149, 149)]
    public void A_color_converts_by_css_color_4(TokenColorSpace space, double c0, double c1, double c2, int red, int green, int blue)
    {
        new TokenColor(space, c0, c1, c2, 0.2).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((red, green, blue, 51));
    }

    // CSS Color 4 14.2.2: an OKLCh lightness of at least 1 is white and at most 0 is black, whatever the chroma.
    [Theory]
    [InlineData(TokenColorSpace.Oklch, 1, 0.3, 30, 255)]
    [InlineData(TokenColorSpace.Oklch, 0, 0.3, 30, 0)]
    [InlineData(TokenColorSpace.Oklab, 1, -0.2, 0.2, 255)]
    [InlineData(TokenColorSpace.Lab, 100, 0, 0, 255)]
    [InlineData(TokenColorSpace.Lab, 0, 0, 0, 0)]
    [InlineData(TokenColorSpace.Hwb, 0, 0, 100, 0)]
    public void A_lightness_at_either_end_is_white_or_black(TokenColorSpace space, double c0, double c1, double c2, int channel)
    {
        new TokenColor(space, c0, c1, c2).TryToSrgbBytes(out var r, out var g, out var b, out _).ShouldBeTrue();

        ((int)r, (int)g, (int)b).ShouldBe((channel, channel, channel));
    }

    // The same bits on every target: this pin holds on net10.0 and on the net48 host (the netstandard2.0 asset). It hashes
    // the bytes of every space and the exact doubles the gamut mapping returns over a grid of each space's range; a
    // change that moves any of them, on any target, fails here first.
    [Fact]
    public void A_grid_of_every_space_converts_to_the_same_bits_on_every_target()
    {
        var hash = 14695981039346656037UL;
        for (var space = TokenColorSpace.Srgb; space <= TokenColorSpace.XyzD50; space++)
        {
            for (var i = 0; i <= 10; i++)
            {
                for (var j = 0; j <= 10; j++)
                {
                    for (var k = 0; k <= 10; k++)
                    {
                        var color = new TokenColor(space, GridValue(space, 0, i), GridValue(space, 1, j), GridValue(space, 2, k));
                        color.TryToSrgbBytes(out var r, out var g, out var b, out _).ShouldBeTrue();
                        hash = Fnv(Fnv(Fnv(hash, r), g), b);
                        if (space is not (TokenColorSpace.Srgb or TokenColorSpace.SrgbLinear or TokenColorSpace.Hsl or TokenColorSpace.Hwb))
                        {
                            SrgbConversion.TryMapToLinearSrgb(color, out var lr, out var lg, out var lb, out var steps).ShouldBeTrue();
                            hash = Fnv(Fnv(Fnv(Fnv(hash, (ulong)BitConverter.DoubleToInt64Bits(lr)), (ulong)BitConverter.DoubleToInt64Bits(lg)), (ulong)BitConverter.DoubleToInt64Bits(lb)), (ulong)steps);
                        }
                    }
                }
            }
        }

        hash.ShouldBe(13784002612992325860UL);
    }

    [Fact]
    public void A_none_hue_converts_as_0_in_a_wide_space()
    {
        new TokenColor(TokenColorSpace.Oklch, 0.65, 0.3, null).TryToSrgbBytes(out var r, out var g, out var b, out _).ShouldBeTrue();
        new TokenColor(TokenColorSpace.Oklch, 0.65, 0.3, 0).TryToSrgbBytes(out var r0, out var g0, out var b0, out _).ShouldBeTrue();

        (r, g, b).ShouldBe((r0, g0, b0));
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

    // Eleven points across each component's Color Module 4.2 range (a hue stops short of 360; lab and oklab a and b
    // span -160 to 160 and -0.5 to 0.5; chroma 0 to 230 and 0 to 0.5).
    private static double GridValue(TokenColorSpace space, int component, int step)
    {
        var (low, high) = (space, component) switch
        {
            (TokenColorSpace.Hsl or TokenColorSpace.Hwb, 0) => (0.0, 359.0),
            (TokenColorSpace.Hsl or TokenColorSpace.Hwb, _) => (0.0, 100.0),
            (TokenColorSpace.Lab or TokenColorSpace.Lch, 0) => (0.0, 100.0),
            (TokenColorSpace.Lab, _) => (-160.0, 160.0),
            (TokenColorSpace.Lch, 1) => (0.0, 230.0),
            (TokenColorSpace.Oklab, 0) or (TokenColorSpace.Oklch, 0) => (0.0, 1.0),
            (TokenColorSpace.Oklab, _) => (-0.5, 0.5),
            (TokenColorSpace.Oklch, 1) => (0.0, 0.5),
            (TokenColorSpace.Lch or TokenColorSpace.Oklch, 2) => (0.0, 359.0),
            _ => (0.0, 1.0),
        };
        return low + ((high - low) * step / 10);
    }

    private static ulong Fnv(ulong hash, ulong value)
    {
        for (var i = 0; i < 8; i++)
        {
            hash = (hash ^ ((value >> (8 * i)) & 0xFF)) * 1099511628211UL;
        }

        return hash;
    }
}

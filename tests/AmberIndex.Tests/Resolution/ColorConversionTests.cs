using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.3, T10.3.3, <c>srgb</c> first: a color converts to 8-bit sRGB channels for game use, each component and the alpha
/// times 255 rounded to the nearest byte (halves away from zero, the same on every target), a <c>none</c> component read as
/// 0 (CSS Color 4, missing components in a conversion). An <c>srgb</c> color is always in gamut, its components checked
/// to [0, 1] (Color Module 4.2), so nothing is clipped. Every other space reports no conversion yet.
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
    [InlineData(TokenColorSpace.SrgbLinear)]
    [InlineData(TokenColorSpace.Hsl)]
    [InlineData(TokenColorSpace.DisplayP3)]
    [InlineData(TokenColorSpace.Oklch)]
    public void Another_space_has_no_conversion_yet(TokenColorSpace space)
    {
        new TokenColor(space, 0.5, 0.1, 0.5).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeFalse();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public void A_color_token_converts_through_the_set()
    {
        var set = Set("""{"brand": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0.5, 0], "alpha": 1, "hex": "#ff8000"}}}""");

        set.GetColor("brand").TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeTrue();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((255, 128, 0, 255));
    }
}

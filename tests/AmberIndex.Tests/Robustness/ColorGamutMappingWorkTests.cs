using AmberIndex.Internal.Values;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The gamut-mapping search (CSS Color 4 14.2.2) on hostile colors: the <c>a</c> and <c>b</c> axes of <c>lab</c> and
/// <c>oklab</c> and the chroma of <c>lch</c> and <c>oklch</c> are unbounded (Color Module 4.2), so a token file can hold
/// any finite number there. The search halves an interval from the color's OKLCh chroma down to 0.0001, so its steps
/// grow with the logarithm of the chroma, never with the chroma itself; a conversion that overflows <see cref="double"/>
/// reports no conversion instead of searching an infinite interval. Nothing throws.
/// </summary>
public sealed class ColorGamutMappingWorkTests
{
    // log2(sqrt(2) * 1.8e308 / 0.0001) is about 1039; a finite OKLCh chroma is at most about 1.3e154 (its square is
    // finite), log2(1.3e154 / 0.0001) about 526.
    private const int MaxSteps = 530;

    public static TheoryData<TokenColorSpace, double, double, double> HostileColors()
    {
        var data = new TheoryData<TokenColorSpace, double, double, double>();
        foreach (var huge in new[] { 1e3, 1e10, 1e100, 1e150, 1e154, 1e155, 1e200, 1e300, double.MaxValue })
        {
            data.Add(TokenColorSpace.Lab, 50, huge, 0);
            data.Add(TokenColorSpace.Lab, 50, -huge, huge);
            data.Add(TokenColorSpace.Lch, 50, huge, 120);
            data.Add(TokenColorSpace.Oklab, 0.5, huge, -huge);
            data.Add(TokenColorSpace.Oklab, 0.5, 0, huge);
            data.Add(TokenColorSpace.Oklch, 0.5, huge, 300);
            data.Add(TokenColorSpace.Oklch, 0.999, huge, 1);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(HostileColors))]
    public void A_huge_component_ends_the_search_in_bounded_steps_without_throwing(TokenColorSpace space, double c0, double c1, double c2)
    {
        var color = new TokenColor(space, c0, c1, c2);

        var converted = SrgbConversion.TryMapToLinearSrgb(color, out var r, out var g, out var b, out var steps);

        steps.ShouldBeLessThanOrEqualTo(MaxSteps);
        if (converted)
        {
            (r is >= 0 and <= 1 && g is >= 0 and <= 1 && b is >= 0 and <= 1).ShouldBeTrue($"({r}, {g}, {b})");
        }
        else
        {
            (r, g, b).ShouldBe((0d, 0d, 0d));
        }

        color.TryToSrgbBytes(out _, out _, out _, out _).ShouldBe(converted);
    }

    [Theory]
    [InlineData(TokenColorSpace.Lab, 50, 1e300, 0)]
    [InlineData(TokenColorSpace.Lch, 50, double.MaxValue, 0)]
    [InlineData(TokenColorSpace.Oklch, 0.5, 1e200, 30)]
    [InlineData(TokenColorSpace.Oklab, 0.5, 1e155, 1e155)]
    public void A_color_whose_conversion_overflows_has_no_conversion(TokenColorSpace space, double c0, double c1, double c2)
    {
        new TokenColor(space, c0, c1, c2, 0.5).TryToSrgbBytes(out var r, out var g, out var b, out var a).ShouldBeFalse();

        ((int)r, (int)g, (int)b, (int)a).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public void An_ordinary_wide_color_takes_a_short_search()
    {
        SrgbConversion.TryMapToLinearSrgb(new TokenColor(TokenColorSpace.Oklch, 0.5, 0.4, 145), out _, out _, out _, out var steps).ShouldBeTrue();

        steps.ShouldBeInRange(1, 13); // log2(0.4 / 0.0001) is about 12
    }
}

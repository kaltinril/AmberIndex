using System;
using AmberIndex.Internal.Numbers;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// The roots and the sine and cosine the color conversions use are built from IEEE 754 additions, multiplications,
/// divisions and square roots only, so every target computes the same bits; the runtime's <c>Math.Pow</c>,
/// <c>Math.Sin</c> and <c>Math.Cos</c> may differ in the last digit between runtimes. A root is checked by raising it
/// back (the runtime's <c>Math.Pow(x, 1.0 / 3)</c> is itself off by up to 1e-14 for tiny or huge x, its exponent not
/// being exactly a third), the sine and cosine against the runtime's within a few units in the last place.
/// </summary>
public sealed class PortableMathTests
{
    [Fact]
    public void Exact_roots_are_exact()
    {
        PortableMath.Cbrt(27).ShouldBe(3);
        PortableMath.Cbrt(-8).ShouldBe(-2);
        PortableMath.Cbrt(0.125).ShouldBe(0.5);
        PortableMath.Root(32, 5).ShouldBe(2);
        PortableMath.Root(1, 5).ShouldBe(1);
        PortableMath.Root(0, 5).ShouldBe(0);
        PortableMath.Cbrt(0).ShouldBe(0);
    }

    [Fact]
    public void Roots_raised_back_give_their_input_within_a_few_ulps()
    {
        foreach (var x in Sweep())
        {
            var cube = PortableMath.Cbrt(x);
            var fifth = PortableMath.Root(x, 5);

            // (y / x) * y * y stays finite for every positive double, where y * y * y can overflow or underflow.
            Math.Abs((cube / x * cube * cube) - 1).ShouldBeLessThan(1.5e-15, $"cube root of {x:R}");
            Math.Abs((fifth / x * fifth * fifth * fifth * fifth) - 1).ShouldBeLessThan(2.5e-15, $"fifth root of {x:R}");
            PortableMath.Cbrt(-x).ShouldBe(-cube);
            // No comparison with Math.Cbrt: it calls the platform C library, and glibc's cbrt is off by more units in
            // the last place than Windows', so it is no oracle. The round trip above bounds the error on every platform.
        }
    }

    [Fact]
    public void Infinity_and_NaN_pass_through_a_root()
    {
        PortableMath.Cbrt(double.PositiveInfinity).ShouldBe(double.PositiveInfinity);
        PortableMath.Cbrt(double.NegativeInfinity).ShouldBe(double.NegativeInfinity);
        double.IsNaN(PortableMath.Cbrt(double.NaN)).ShouldBeTrue();
    }

    [Fact]
    public void Sine_and_cosine_of_degrees_match_the_runtime()
    {
        for (var i = 0; i < 360_000; i++)
        {
            var degrees = i / 1000.0;
            PortableMath.SinCosDegrees(degrees, out var sin, out var cos);

            var radians = degrees * Math.PI / 180;
            var sinError = Math.Abs(sin - Math.Sin(radians));
            var cosError = Math.Abs(cos - Math.Cos(radians));

            // The messages are built only for a failing step: two interpolations per step would dominate the loop.
            if (!(sinError < 1.5e-15))
            {
                sinError.ShouldBeLessThan(1.5e-15, $"sin {degrees}");
            }

            if (!(cosError < 1.5e-15))
            {
                cosError.ShouldBeLessThan(1.5e-15, $"cos {degrees}");
            }
        }
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(90, 1, 0)]
    [InlineData(180, 0, -1)]
    [InlineData(270, -1, 0)]
    public void Quarter_turns_are_exact(double degrees, double sin, double cos)
    {
        PortableMath.SinCosDegrees(degrees, out var s, out var c);

        (s, c).ShouldBe((sin, cos));
    }

    private static double[] Sweep()
    {
        var values = new double[2000 + 6];
        for (var i = 0; i < 2000; i++)
        {
            values[i] = Math.Pow(10, (i / 10.0) - 100); // 1e-100 to about 1e100
        }

        values[2000] = double.Epsilon;
        values[2001] = 2.2250738585072014E-308; // smallest normal
        values[2002] = 1e-310; // subnormal
        values[2003] = double.MaxValue;
        values[2004] = 0.5;
        values[2005] = 7.999999999999999;
        return values;
    }
}

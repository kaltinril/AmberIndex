using System;

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// Roots, sine and cosine built from IEEE 754 additions, multiplications, divisions and square roots only, which round
/// the same on every target. <c>Math.Pow</c>, <c>Math.Sin</c> and <c>Math.Cos</c> call the platform's math library,
/// whose last digit can differ between .NET Framework, .NET and Unity's runtimes, and the color conversions must give
/// the same bytes on all of them.
/// </summary>
internal static class PortableMath
{
    private const long MantissaMask = 0x000F_FFFF_FFFF_FFFFL;
    private const double TwoTo54 = 18014398509481984.0;
    private const double RadiansPerDegree = Math.PI / 180;

    /// <summary>Returns the real cube root of <paramref name="x"/>, negative for a negative <paramref name="x"/>.</summary>
    public static double Cbrt(double x) => x < 0 ? -Root(-x, 3) : Root(x, 3);

    /// <summary>
    /// Returns <paramref name="x"/> to the power 1/<paramref name="n"/>, within about one unit in the last place, for
    /// <paramref name="x"/> at least 0 and <paramref name="n"/> 3 or 5. Zero, positive infinity and NaN return themselves.
    /// </summary>
    public static double Root(double x, int n)
    {
        if (!(x > 0) || double.IsPositiveInfinity(x))
        {
            return x;
        }

        var bits = BitConverter.DoubleToInt64Bits(x);
        var exponent = (int)(bits >> 52) - 1023;
        if (exponent == -1023)
        {
            bits = BitConverter.DoubleToInt64Bits(x * TwoTo54);
            exponent = (int)(bits >> 52) - 1023 - 54;
        }

        // x = m * 2^(quotient * n) with m in [1, 2^n), so the root is root(m) * 2^quotient and the power of two is exact.
        var quotient = exponent >= 0 ? exponent / n : -((n - 1 - exponent) / n);
        var remainder = exponent - (quotient * n);
        var m = BitConverter.Int64BitsToDouble((bits & MantissaMask) | ((long)(1023 + remainder) << 52));

        // Newton's method from the chord of root(m) over [1, 2^n); ten steps settle n = 5 from its worst start.
        var y = 1 + ((m - 1) / ((1 << n) - 1));
        for (var step = 0; step < 10; step++)
        {
            var power = y;
            for (var k = 2; k < n; k++)
            {
                power *= y;
            }

            y = (((n - 1) * y) + (m / power)) / n;
        }

        return y * BitConverter.Int64BitsToDouble((long)(quotient + 1023) << 52);
    }

    /// <summary>Returns the sine and cosine of <paramref name="degrees"/>, an angle in [0, 360).</summary>
    public static void SinCosDegrees(double degrees, out double sin, out double cos)
    {
        // Each subtraction is exact (Sterbenz lemma), so the reduction to [0, 45] degrees adds no error.
        var quadrant = 0;
        if (degrees >= 270)
        {
            quadrant = 3;
            degrees -= 270;
        }
        else if (degrees >= 180)
        {
            quadrant = 2;
            degrees -= 180;
        }
        else if (degrees >= 90)
        {
            quadrant = 1;
            degrees -= 90;
        }

        double s, c;
        if (degrees > 45)
        {
            var radians = (90 - degrees) * RadiansPerDegree;
            s = CosPolynomial(radians);
            c = SinPolynomial(radians);
        }
        else
        {
            var radians = degrees * RadiansPerDegree;
            s = SinPolynomial(radians);
            c = CosPolynomial(radians);
        }

        switch (quadrant)
        {
            case 1:
                sin = c;
                cos = -s;
                break;
            case 2:
                sin = -s;
                cos = -c;
                break;
            case 3:
                sin = -c;
                cos = s;
                break;
            default:
                sin = s;
                cos = c;
                break;
        }
    }

    // Taylor series on [0, pi/4]; the first term left out is below 1e-17.
    private static double SinPolynomial(double r)
    {
        var r2 = r * r;
        return r * (1 + (r2 * ((-1.0 / 6) + (r2 * ((1.0 / 120) + (r2 * ((-1.0 / 5040) + (r2 * ((1.0 / 362880)
            + (r2 * ((-1.0 / 39916800) + (r2 * ((1.0 / 6227020800) + (r2 * ((-1.0 / 1307674368000)
            + (r2 * (1.0 / 355687428096000)))))))))))))))));
    }

    private static double CosPolynomial(double r)
    {
        var r2 = r * r;
        return 1 + (r2 * (-0.5 + (r2 * ((1.0 / 24) + (r2 * ((-1.0 / 720) + (r2 * ((1.0 / 40320)
            + (r2 * ((-1.0 / 3628800) + (r2 * ((1.0 / 479001600) + (r2 * ((-1.0 / 87178291200)
            + (r2 * (1.0 / 20922789888000))))))))))))))));
    }
}

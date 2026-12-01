using System;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Internal.Values;

/// <summary>
/// <see cref="TokenColor.TryToSrgbBytes"/>: CSS Color 4's sample conversions (conversions.js, <c>hslToRgb</c>,
/// <c>hwbToRgb</c>) and, for a color outside the sRGB gamut, its binary search on OKLCh chroma with local MINDE
/// (14.2.2: deltaEOK, a JND of 0.02, the clipped color once within it). Only IEEE 754 basic operations, square roots and
/// <see cref="PortableMath"/> are used, so every target produces the same bytes.
/// </summary>
internal static class SrgbConversion
{
    private const double Jnd = 0.02;
    private const double SearchEpsilon = 0.0001;
    private const double D50X = 0.3457 / 0.3585;
    private const double D50Z = (1.0 - 0.3457 - 0.3585) / 0.3585;
    private const double Kappa = 24389.0 / 27;
    private const double LabEpsilon = 216.0 / 24389;

    private static readonly double[] LinearSrgbToXyz =
    [
        506752.0 / 1228815, 87881.0 / 245763, 12673.0 / 70218,
        87098.0 / 409605, 175762.0 / 245763, 12673.0 / 175545,
        7918.0 / 409605, 87881.0 / 737289, 1001167.0 / 1053270,
    ];

    private static readonly double[] XyzToLinearSrgb =
    [
        12831.0 / 3959, -329.0 / 214, -1974.0 / 3959,
        -851781.0 / 878810, 1648619.0 / 878810, 36519.0 / 878810,
        705.0 / 12673, -2585.0 / 12673, 705.0 / 667,
    ];

    private static readonly double[] LinearP3ToXyz =
    [
        608311.0 / 1250200, 189793.0 / 714400, 198249.0 / 1000160,
        35783.0 / 156275, 247089.0 / 357200, 198249.0 / 2500400,
        0, 32229.0 / 714400, 5220557.0 / 5000800,
    ];

    private static readonly double[] LinearA98ToXyz =
    [
        573536.0 / 994567, 263643.0 / 1420810, 187206.0 / 994567,
        591459.0 / 1989134, 6239551.0 / 9945670, 374412.0 / 4972835,
        53769.0 / 1989134, 351524.0 / 4972835, 4929758.0 / 4972835,
    ];

    private static readonly double[] LinearProphotoToXyzD50 =
    [
        0.79776664490064230, 0.13518129740053308, 0.03134773412839220,
        0.28807482881940130, 0.71183523424187300, 0.00008993693872564,
        0, 0, 0.82510460251046020,
    ];

    private static readonly double[] LinearRec2020ToXyz =
    [
        63426534.0 / 99577255, 20160776.0 / 139408157, 47086771.0 / 278816314,
        26158966.0 / 99577255, 472592308.0 / 697040785, 8267143.0 / 139408157,
        0, 19567812.0 / 697040785, 295819943.0 / 278816314,
    ];

    private static readonly double[] D50ToD65 =
    [
        0.955473421488075, -0.02309845494876471, 0.06325924320057072,
        -0.0283697093338637, 1.0099953980813041, 0.021041441191917323,
        0.012314014864481998, -0.020507649298898964, 1.330365926242124,
    ];

    private static readonly double[] XyzToLms =
    [
        0.8190224379967030, 0.3619062600528904, -0.1288737815209879,
        0.0329836539323885, 0.9292868615863434, 0.0361446663506424,
        0.0481771893596242, 0.2642395317527308, 0.6335478284694309,
    ];

    private static readonly double[] LmsToOklab =
    [
        0.2104542683093140, 0.7936177747023054, -0.0040720430116193,
        1.9779985324311684, -2.4285922420485799, 0.4505937096174110,
        0.0259040424655478, 0.7827717124575296, -0.8086757549230774,
    ];

    private static readonly double[] LmsToXyz =
    [
        1.2268798758459243, -0.5578149944602171, 0.2813910456659647,
        -0.0405757452148008, 1.1122868032803170, -0.0717110580655164,
        -0.0763729366746601, -0.4214933324022432, 1.5869240198367816,
    ];

    private static readonly double[] OklabToLms =
    [
        1.0, 0.3963377773761749, 0.2158037573099136,
        1.0, -0.1055613458156586, -0.0638541728258133,
        1.0, -0.0894841775298119, -1.2914855480194092,
    ];

    /// <summary>See <see cref="TokenColor.TryToSrgbBytes"/>.</summary>
    public static bool TryToSrgbBytes(in TokenColor color, out byte red, out byte green, out byte blue, out byte alpha)
    {
        var c0 = color.Component0 ?? 0;
        var c1 = color.Component1 ?? 0;
        var c2 = color.Component2 ?? 0;
        switch (color.ColorSpace)
        {
            case TokenColorSpace.Srgb:
                red = ToByte(c0);
                green = ToByte(c1);
                blue = ToByte(c2);
                break;
            case TokenColorSpace.SrgbLinear:
                red = LinearToByte(c0);
                green = LinearToByte(c1);
                blue = LinearToByte(c2);
                break;
            case TokenColorSpace.Hsl:
                var lightness = c2 / 100;
                var chroma = c1 / 100 * Math.Min(lightness, 1 - lightness);
                red = ToByte(HslChannel(0, c0, lightness, chroma));
                green = ToByte(HslChannel(8, c0, lightness, chroma));
                blue = ToByte(HslChannel(4, c0, lightness, chroma));
                break;
            case TokenColorSpace.Hwb:
                var white = c1 / 100;
                var black = c2 / 100;
                if (white + black >= 1)
                {
                    red = green = blue = ToByte(white / (white + black));
                    break;
                }

                var span = 1 - white - black;
                red = ToByte((HslChannel(0, c0, 0.5, 0.5) * span) + white);
                green = ToByte((HslChannel(8, c0, 0.5, 0.5) * span) + white);
                blue = ToByte((HslChannel(4, c0, 0.5, 0.5) * span) + white);
                break;
            default:
                if (!TryMapToLinearSrgb(color, out var r, out var g, out var b, out _))
                {
                    red = green = blue = alpha = 0;
                    return false;
                }

                red = LinearToByte(r);
                green = LinearToByte(g);
                blue = LinearToByte(b);
                break;
        }

        alpha = ToByte(color.Alpha);
        return true;
    }

    /// <summary>
    /// Converts a color in any space but <c>srgb</c>, <c>srgb-linear</c>, <c>hsl</c> and <c>hwb</c> to linear-light sRGB
    /// in [0, 1], gamut mapped by CSS Color 4 14.2.2. Returns false, with zeros, when the color's OKLab lightness or
    /// chroma overflows <see cref="double"/> (a huge <c>a</c>, <c>b</c> or chroma, which the Color Module leaves
    /// unbounded). <paramref name="steps"/> counts the search's halvings, for the robustness tests.
    /// </summary>
    public static bool TryMapToLinearSrgb(in TokenColor color, out double red, out double green, out double blue, out int steps)
    {
        steps = 0;
        double lightness, a, b;
        switch (color.ColorSpace)
        {
            case TokenColorSpace.Oklab:
                lightness = color.Component0 ?? 0;
                a = color.Component1 ?? 0;
                b = color.Component2 ?? 0;
                break;
            case TokenColorSpace.Oklch:
                lightness = color.Component0 ?? 0;
                PortableMath.SinCosDegrees(color.Component2 ?? 0, out var sin, out var cos);
                a = (color.Component1 ?? 0) * cos;
                b = (color.Component1 ?? 0) * sin;
                break;
            default:
                ToXyzD65(color, out var x, out var y, out var z);
                XyzToOklab(x, y, z, out lightness, out a, out b);
                break;
        }

        // A finite chroma bounds the search below about 530 halvings; an infinite one would never end it.
        var originChroma = Math.Sqrt((a * a) + (b * b));
        if (!ValueChecks.IsFinite(lightness) || !ValueChecks.IsFinite(originChroma))
        {
            red = green = blue = 0;
            return false;
        }

        if (lightness >= 1 || lightness <= 0)
        {
            red = green = blue = lightness >= 1 ? 1 : 0;
            return true;
        }

        OklabToLinearSrgb(lightness, a, b, out red, out green, out blue);
        if (InGamut(red, green, blue))
        {
            return true;
        }

        // Clipping each linear channel to [0, 1] is clipping the gamma-encoded one: the transfer function is monotonic
        // and fixes 0 and 1.
        red = Clip(red);
        green = Clip(green);
        blue = Clip(blue);
        var difference = DeltaEok(red, green, blue, lightness, a, b);
        if (difference < Jnd)
        {
            return true;
        }

        // Scaling a and b keeps the OKLCh hue, as setting the chroma of the OKLCh color does.
        var low = 0.0;
        var high = originChroma;
        var lowInGamut = true;
        while (high - low > SearchEpsilon)
        {
            steps++;
            var chroma = (low + high) / 2;
            var scale = chroma / originChroma;
            var currentA = a * scale;
            var currentB = b * scale;
            OklabToLinearSrgb(lightness, currentA, currentB, out var r, out var g, out var bl);
            if (lowInGamut && InGamut(r, g, bl))
            {
                low = chroma;
                continue;
            }

            red = Clip(r);
            green = Clip(g);
            blue = Clip(bl);
            difference = DeltaEok(red, green, blue, lightness, currentA, currentB);
            if (difference < Jnd)
            {
                if (Jnd - difference < SearchEpsilon)
                {
                    return true;
                }

                lowInGamut = false;
                low = chroma;
            }
            else
            {
                high = chroma;
            }
        }

        return true;
    }

    // A channel in [0, 1] to a byte, halves away from zero; an hsl or hwb channel may miss the range by a rounding error.
    private static byte ToByte(double channel) => (byte)Math.Round(channel * 255, MidpointRounding.AwayFromZero);

    // CSS Color 4 gam_sRGB, then ToByte, for a channel in [0, 1]. Above the linear segment the encoding is
    // linear^(1/2.4), and the byte is found by comparing linear^5 with each rounding boundary's linear^12 (2.4 = 12/5).
    private static byte LinearToByte(double linear)
    {
        if (linear <= 0.0031308)
        {
            return ToByte(12.92 * linear);
        }

        var square = linear * linear;
        var power5 = square * square * linear;
        var low = 10; // the encoding of 0.0031308 is 0.04045, 10.3 after times 255
        var high = 255;
        while (low < high)
        {
            var candidate = (low + high + 1) / 2;
            var boundary = (((candidate - 0.5) / 255) + 0.055) / 1.055;
            var boundary2 = boundary * boundary;
            var boundary4 = boundary2 * boundary2;
            if (power5 >= boundary4 * boundary4 * boundary4)
            {
                low = candidate;
            }
            else
            {
                high = candidate - 1;
            }
        }

        return (byte)low;
    }

    // CSS Color 4 hslToRgb's f(n), for a hue in degrees and a lightness in [0, 1]; chroma is saturation * min(l, 1 - l).
    private static double HslChannel(int n, double hue, double lightness, double chroma)
    {
        var k = (n + (hue / 30)) % 12;
        return lightness - (chroma * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)));
    }

    private static void ToXyzD65(in TokenColor color, out double x, out double y, out double z)
    {
        var c0 = color.Component0 ?? 0;
        var c1 = color.Component1 ?? 0;
        var c2 = color.Component2 ?? 0;
        switch (color.ColorSpace)
        {
            case TokenColorSpace.DisplayP3:
                Multiply(LinearP3ToXyz, SrgbDecode(c0), SrgbDecode(c1), SrgbDecode(c2), out x, out y, out z);
                return;
            case TokenColorSpace.A98Rgb:
                Multiply(LinearA98ToXyz, A98Decode(c0), A98Decode(c1), A98Decode(c2), out x, out y, out z);
                return;
            case TokenColorSpace.ProphotoRgb:
                Multiply(LinearProphotoToXyzD50, ProphotoDecode(c0), ProphotoDecode(c1), ProphotoDecode(c2), out x, out y, out z);
                Multiply(D50ToD65, x, y, z, out x, out y, out z);
                return;
            case TokenColorSpace.Rec2020:
                Multiply(LinearRec2020ToXyz, Pow2Point4(c0), Pow2Point4(c1), Pow2Point4(c2), out x, out y, out z);
                return;
            case TokenColorSpace.XyzD50:
                Multiply(D50ToD65, c0, c1, c2, out x, out y, out z);
                return;
            case TokenColorSpace.Lab:
                LabToXyzD50(c0, c1, c2, out x, out y, out z);
                Multiply(D50ToD65, x, y, z, out x, out y, out z);
                return;
            case TokenColorSpace.Lch:
                PortableMath.SinCosDegrees(c2, out var sin, out var cos);
                LabToXyzD50(c0, c1 * cos, c1 * sin, out x, out y, out z);
                Multiply(D50ToD65, x, y, z, out x, out y, out z);
                return;
            default:
                x = c0;
                y = c1;
                z = c2;
                return;
        }
    }

    // CSS Color 4 lin_sRGB (and lin_P3) for a channel in [0, 1].
    private static double SrgbDecode(double channel) =>
        channel <= 0.04045 ? channel / 12.92 : Pow2Point4((channel + 0.055) / 1.055);

    // u^2.4 = u^2 * (u^2)^(1/5).
    private static double Pow2Point4(double u)
    {
        var square = u * u;
        return square * PortableMath.Root(square, 5);
    }

    // u^(563/256) = u^2 * (u^(1/256))^51, the 256th root by eight square roots.
    private static double A98Decode(double u)
    {
        var root = u;
        for (var i = 0; i < 8; i++)
        {
            root = Math.Sqrt(root);
        }

        var root2 = root * root;
        var root4 = root2 * root2;
        var root8 = root4 * root4;
        var root16 = root8 * root8;
        var root32 = root16 * root16;
        return u * u * (root32 * root16 * root2 * root);
    }

    // u^1.8 = u * (u^4)^(1/5) above the linear segment.
    private static double ProphotoDecode(double u)
    {
        if (u <= 16.0 / 512)
        {
            return u / 16;
        }

        var square = u * u;
        return u * PortableMath.Root(square * square, 5);
    }

    private static void LabToXyzD50(double lightness, double a, double b, out double x, out double y, out double z)
    {
        var lightness116 = lightness / 116;
        var a500 = a / 500;
        var b200 = b / 200;
        var f1 = lightness116 + (16.0 / 116);
        var f0 = f1 + a500;
        var f2 = f1 - b200;
        var f0Cubed = f0 * f0 * f0;
        var f2Cubed = f2 * f2 * f2;
        x = (f0Cubed > LabEpsilon ? f0Cubed : (lightness116 + a500) * (116 / Kappa)) * D50X;
        var y116 = (lightness + 16) / 116;
        y = lightness > Kappa * LabEpsilon ? y116 * y116 * y116 : lightness / Kappa;
        z = (f2Cubed > LabEpsilon ? f2Cubed : (lightness116 - b200) * (116 / Kappa)) * D50Z;
    }

    private static void XyzToOklab(double x, double y, double z, out double lightness, out double a, out double b)
    {
        Multiply(XyzToLms, x, y, z, out var l, out var m, out var s);
        Multiply(LmsToOklab, PortableMath.Cbrt(l), PortableMath.Cbrt(m), PortableMath.Cbrt(s), out lightness, out a, out b);
    }

    private static void OklabToLinearSrgb(double lightness, double a, double b, out double red, out double green, out double blue)
    {
        Multiply(OklabToLms, lightness, a, b, out var l, out var m, out var s);
        Multiply(LmsToXyz, l * l * l, m * m * m, s * s * s, out var x, out var y, out var z);
        Multiply(XyzToLinearSrgb, x, y, z, out red, out green, out blue);
    }

    // Euclidean distance in OKLab between a linear sRGB color and an OKLab one.
    private static double DeltaEok(double red, double green, double blue, double lightness, double a, double b)
    {
        Multiply(LinearSrgbToXyz, red, green, blue, out var x, out var y, out var z);
        XyzToOklab(x, y, z, out var l2, out var a2, out var b2);
        var dl = lightness - l2;
        var da = a - a2;
        var db = b - b2;
        return Math.Sqrt((dl * dl) + (da * da) + (db * db));
    }

    // NaN, from an overflowing step of the search, is outside the gamut.
    private static bool InGamut(double red, double green, double blue) =>
        red is >= 0 and <= 1 && green is >= 0 and <= 1 && blue is >= 0 and <= 1;

    // NaN clips to 0, so a clipped channel is always a byte LinearToByte can take.
    private static double Clip(double channel) => channel > 1 ? 1 : channel >= 0 ? channel : 0;

    private static void Multiply(double[] m, double x, double y, double z, out double r0, out double r1, out double r2)
    {
        r0 = (m[0] * x) + (m[1] * y) + (m[2] * z);
        r1 = (m[3] * x) + (m[4] * y) + (m[5] * z);
        r2 = (m[6] * x) + (m[7] * y) + (m[8] * z);
    }
}

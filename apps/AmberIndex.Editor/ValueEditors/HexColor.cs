namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Globalization;

/// <summary>Channels read from CSS hex text; <see cref="Alpha"/> is null when the text has none.</summary>
internal readonly record struct HexRgba(byte Red, byte Green, byte Blue, byte? Alpha);

/// <summary>Reads and writes CSS hex colors: <c>#RGB</c>, <c>#RGBA</c>, <c>#RRGGBB</c> and <c>#RRGGBBAA</c>, the <c>#</c> optional.</summary>
internal static class HexColor
{
    /// <summary>Reads hex text, trimmed, in either case.</summary>
    public static bool TryParse(string text, out HexRgba color)
    {
        color = default;
        var span = text.AsSpan().Trim();
        if (span.Length > 0 && span[0] == '#')
        {
            span = span[1..];
        }

        Span<int> digits = stackalloc int[8];
        if (span.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        for (var i = 0; i < span.Length; i++)
        {
            digits[i] = Digit(span[i]);
            if (digits[i] < 0)
            {
                return false;
            }
        }

        if (span.Length <= 4)
        {
            color = new HexRgba(Short(digits[0]), Short(digits[1]), Short(digits[2]), span.Length == 4 ? Short(digits[3]) : null);
        }
        else
        {
            color = new HexRgba(Long(digits, 0), Long(digits, 1), Long(digits, 2), span.Length == 8 ? Long(digits, 3) : null);
        }

        return true;
    }

    /// <summary>Writes <c>#rrggbb</c> when <paramref name="alpha"/> is 255 and <c>#rrggbbaa</c> otherwise.</summary>
    public static string Format(byte red, byte green, byte blue, byte alpha, bool uppercase)
    {
        var format = uppercase ? "X2" : "x2";
        var text = "#" + red.ToString(format, CultureInfo.InvariantCulture)
            + green.ToString(format, CultureInfo.InvariantCulture)
            + blue.ToString(format, CultureInfo.InvariantCulture);
        return alpha == 255 ? text : text + alpha.ToString(format, CultureInfo.InvariantCulture);
    }

    private static byte Short(int digit) => (byte)((digit << 4) | digit);

    private static byte Long(Span<int> digits, int channel) => (byte)((digits[channel * 2] << 4) | digits[(channel * 2) + 1]);

    private static int Digit(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };
}

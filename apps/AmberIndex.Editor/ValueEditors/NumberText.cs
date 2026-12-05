namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Globalization;

/// <summary>Number display and step arithmetic for the number fields.</summary>
internal static class NumberText
{
    private const int MaxDecimals = 15;

    /// <summary>Returns the shortest invariant text that reads back as the same <see cref="double"/>.</summary>
    public static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns <paramref name="start"/> plus <paramref name="count"/> times <paramref name="increment"/>, rounded to the
    /// decimals of the start and the increment, so 0.2 plus 0.1 is 0.3 and a dragged value never shows 12.300000000000001.
    /// </summary>
    public static double Step(double start, double increment, int count)
    {
        var decimals = Math.Max(Decimals(start), Decimals(increment));
        return Math.Round(start + (count * increment), decimals, MidpointRounding.AwayFromZero);
    }

    /// <summary>Returns how many digits follow the decimal point in the shortest text of <paramref name="value"/>, at most 15.</summary>
    public static int Decimals(double value)
    {
        var text = Format(Math.Abs(value));
        var exponent = text.IndexOfAny(['E', 'e']);
        var mantissa = exponent < 0 ? text : text[..exponent];
        var point = mantissa.IndexOf('.', StringComparison.Ordinal);
        var decimals = point < 0 ? 0 : mantissa.Length - point - 1;
        if (exponent >= 0)
        {
            decimals -= int.Parse(text.AsSpan(exponent + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        return Math.Clamp(decimals, 0, MaxDecimals);
    }
}

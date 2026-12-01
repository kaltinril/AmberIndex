using System;
using System.Numerics;

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// Writes the shortest decimal that parses back to the same value, using the exact free-format algorithm of
/// Steele and White as refined by Burger and Dybvig ("Printing Floating-Point Numbers Quickly and Accurately",
/// PLDI 1996) on <see cref="BigInteger"/>, then lays it out like ECMAScript <c>Number::toString</c>.
/// </summary>
internal static class ShortestFormatter
{
    // 17 significant digits always identify a double (9 a float).
    private const int MaxDigits = 17;

    // Enough for a sign and 21 integer digits, for "-0.00000" and 17 digits, and for "-d." 16 digits "e-324".
    private const int MaxLength = 32;

    // (x * 78913) >> 18 approximates floor(x * log10(2)); the estimate of k is corrected exactly afterwards.
    private const int Log10Of2Numerator = 78913;
    private const int Log10Of2Shift = 18;

    /// <summary>Formats finite bits. Zero of either sign is written <c>0</c>.</summary>
    public static string Format(ulong bits, BinaryFormat format)
    {
        format.Decompose(bits, out var negative, out var significand, out var exponent);
        if (significand == 0)
        {
            return "0";
        }

        Span<byte> digits = stackalloc byte[MaxDigits];
        var decimalExponent = GenerateShortestDigits(significand, exponent, format, digits, out var digitCount);
        return Layout(negative, digits.Slice(0, digitCount), decimalExponent);
    }

    /// <summary>
    /// Fills <paramref name="digits"/> with d1..dn such that 0.d1...dn * 10^(return value) is the shortest decimal
    /// that rounds (half to even, as <see cref="NumberParser"/> does) to significand * 2^exponent, choosing the
    /// closer candidate for the last digit and the even one on a tie.
    /// </summary>
    private static int GenerateShortestDigits(ulong significand, int exponent, BinaryFormat format, Span<byte> digits, out int digitCount)
    {
        // An even significand owns the halfway points to its neighbours, so those bounds are inclusive.
        var inclusive = (significand & 1) == 0;

        // At a power of two (other than the smallest normal) the neighbour below is half as far as the one above.
        var unevenGaps = significand == format.HiddenBit && exponent > format.MinExponent;

        // value = r / s; the halfway points to the neighbours are (r + mPlus) / s and (r - mMinus) / s.
        BigInteger r, s, mPlus, mMinus;
        var f = new BigInteger(significand);
        if (exponent >= 0)
        {
            var unit = BigInteger.One << exponent;
            if (unevenGaps)
            {
                r = f * unit * 4;
                s = 4;
                mPlus = unit * 2;
                mMinus = unit;
            }
            else
            {
                r = f * unit * 2;
                s = 2;
                mPlus = unit;
                mMinus = unit;
            }
        }
        else if (unevenGaps)
        {
            r = f * 4;
            s = BigInteger.One << (2 - exponent);
            mPlus = 2;
            mMinus = BigInteger.One;
        }
        else
        {
            r = f * 2;
            s = BigInteger.One << (1 - exponent);
            mPlus = BigInteger.One;
            mMinus = BigInteger.One;
        }

        // Estimate k with 10^(k-1) <= value < 10^k, then correct it exactly below.
        var log2 = exponent + BinaryFormat.BitLength(significand) - 1;
        var k = ((log2 * Log10Of2Numerator) >> Log10Of2Shift) + 1;
        if (k >= 0)
        {
            s *= BigInteger.Pow(10, k);
        }
        else
        {
            var scale = BigInteger.Pow(10, -k);
            r *= scale;
            mPlus *= scale;
            mMinus *= scale;
        }

        // k must be the smallest exponent for which the upper bound stays below 10^k.
        while (inclusive ? r + mPlus >= s : r + mPlus > s)
        {
            s *= 10;
            k++;
        }

        while (inclusive ? (r + mPlus) * 10 < s : (r + mPlus) * 10 <= s)
        {
            r *= 10;
            mPlus *= 10;
            mMinus *= 10;
            k--;
        }

        digitCount = 0;
        while (true)
        {
            r *= 10;
            mPlus *= 10;
            mMinus *= 10;
            var digit = (byte)BigInteger.DivRem(r, s, out r);

            var lowReached = inclusive ? r <= mMinus : r < mMinus;
            var highReached = inclusive ? r + mPlus >= s : r + mPlus > s;
            if (!lowReached && !highReached)
            {
                digits[digitCount++] = digit;
                continue;
            }

            // The loop invariant r + mPlus < s (or <= s) before this step keeps digit + 1 at most 9 when highReached.
            // When both candidates are equally close, the even digit wins (the ECMAScript rule): the float
            // 2097152.75 lies exactly between 2097152.7 and 2097152.8 and is written 2097152.8.
            if (lowReached && highReached)
            {
                var comparison = (r * 2).CompareTo(s);
                if (comparison > 0 || (comparison == 0 && (digit & 1) != 0))
                {
                    digit++;
                }
            }
            else if (highReached)
            {
                digit++;
            }

            digits[digitCount++] = digit;
            return k;
        }
    }

    /// <summary>
    /// ECMAScript <c>Number::toString</c> layout of value = 0.d1...dn * 10^n: plain digits for
    /// 1e-6 &lt;= |value| &lt; 1e21, otherwise one digit, an optional fraction, then <c>e+</c> or <c>e-</c> and the exponent.
    /// </summary>
    private static string Layout(bool negative, ReadOnlySpan<byte> digits, int n)
    {
        Span<char> text = stackalloc char[MaxLength];
        var length = 0;
        if (negative)
        {
            text[length++] = '-';
        }

        var digitCount = digits.Length;
        if (digitCount <= n && n <= 21)
        {
            AppendDigits(text, ref length, digits);
            AppendZeros(text, ref length, n - digitCount);
        }
        else if (n > 0 && n <= 21)
        {
            AppendDigits(text, ref length, digits.Slice(0, n));
            text[length++] = '.';
            AppendDigits(text, ref length, digits.Slice(n));
        }
        else if (n > -6 && n <= 0)
        {
            text[length++] = '0';
            text[length++] = '.';
            AppendZeros(text, ref length, -n);
            AppendDigits(text, ref length, digits);
        }
        else
        {
            AppendDigits(text, ref length, digits.Slice(0, 1));
            if (digitCount > 1)
            {
                text[length++] = '.';
                AppendDigits(text, ref length, digits.Slice(1));
            }

            var exponent = n - 1;
            text[length++] = 'e';
            text[length++] = exponent < 0 ? '-' : '+';
            var magnitude = exponent < 0 ? -exponent : exponent;
            if (magnitude >= 100)
            {
                text[length++] = (char)('0' + (magnitude / 100));
            }

            if (magnitude >= 10)
            {
                text[length++] = (char)('0' + (magnitude / 10 % 10));
            }

            text[length++] = (char)('0' + (magnitude % 10));
        }

        return text.Slice(0, length).ToString();
    }

    private static void AppendDigits(Span<char> text, ref int length, ReadOnlySpan<byte> digits)
    {
        foreach (var digit in digits)
        {
            text[length++] = (char)('0' + digit);
        }
    }

    private static void AppendZeros(Span<char> text, ref int length, int count)
    {
        for (var i = 0; i < count; i++)
        {
            text[length++] = '0';
        }
    }
}

using System;
using System.Diagnostics;
using System.Numerics;

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// Converts an RFC 8259 number lexeme to the correctly rounded (round half to even) bits of a binary format.
/// Only integer arithmetic is used, so the result cannot depend on how a runtime evaluates floating point (x87
/// extended precision on 32-bit Mono, contraction in IL2CPP's C++). Short lexemes take an exact 128-bit path;
/// the rest, and the tests' oracle, take the <see cref="BigInteger"/> path.
/// </summary>
internal static class NumberParser
{
    // A tie between two adjacent doubles needs at most 768 significant digits to write exactly (floats far fewer).
    // Digits after the 800th can only move the value off such a tie, so they are folded into one sticky digit.
    private const int MaxKeptDigits = 800;

    // The digits a lexeme may have and take the small buffer: the fast path's limit, which almost every lexeme is within.
    // The buffer for all 800 is zeroed on every parse it is allocated in (locals are initialized), so it is taken only
    // when a lexeme needs it.
    private const int ShortKeptDigits = 19;

    // Every lexeme whose value is 10^400 or more overflows, and every one below 10^-400 underflows to zero, in both
    // formats; the limit keeps the big-integer work bounded for any input.
    private const int MaxDecimalMagnitude = 400;

    // Above int.MaxValue + MaxDecimalMagnitude: position adds the integer digit count and subtracts the leading-zero
    // count (each up to about 2.1e9 for a 2 GB lexeme), so a smaller cap could let "0.<1e9 zeros>1e<huge>" saturate
    // and land below -MaxDecimalMagnitude, reading as zero instead of overflowing.
    private const long ExponentSaturation = 100_000_000_000_000L;

    // The fast path divides by 5^n for n up to 27, the largest power of five below 2^63, in pieces of at most
    // 5^13, the largest below 2^32.
    private const int MaxFastFractionDigits = 27;
    private const int MaxFivePowerChunk = 13;

    private static readonly ulong[] PowersOfFive = CreatePowersOfFive(MaxFastFractionDigits);

    internal static readonly ulong[] PowersOfTen =
    {
        1UL, 10UL, 100UL, 1_000UL, 10_000UL, 100_000UL, 1_000_000UL, 10_000_000UL, 100_000_000UL, 1_000_000_000UL,
        10_000_000_000UL, 100_000_000_000UL, 1_000_000_000_000UL, 10_000_000_000_000UL, 100_000_000_000_000UL,
        1_000_000_000_000_000UL, 10_000_000_000_000_000UL, 100_000_000_000_000_000UL, 1_000_000_000_000_000_000UL,
        10_000_000_000_000_000_000UL,
    };

    /// <summary>
    /// Returns false when the lexeme is not a JSON number or its value is beyond the finite range of the format.
    /// Values too small for the format round to a signed zero.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> lexeme, BinaryFormat format, out ulong bits) =>
        TryParse(lexeme, format, allowFastPath: true, out bits);

    /// <summary>
    /// <see cref="TryParse(ReadOnlySpan{byte}, BinaryFormat, out ulong)"/> with every value rounded on the
    /// <see cref="BigInteger"/> path: the oracle the fast path is tested against.
    /// </summary>
    public static bool TryParseExact(ReadOnlySpan<byte> lexeme, BinaryFormat format, out ulong bits) =>
        TryParse(lexeme, format, allowFastPath: false, out bits);

    private static bool TryParse(ReadOnlySpan<byte> lexeme, BinaryFormat format, bool allowFastPath, out ulong bits)
    {
        bits = 0;
        var length = lexeme.Length;
        var i = 0;

        var negative = i < length && lexeme[i] == (byte)'-';
        if (negative)
        {
            i++;
        }

        var integerStart = i;
        if (i < length && lexeme[i] == (byte)'0')
        {
            i++;
        }
        else if (i < length && lexeme[i] >= (byte)'1' && lexeme[i] <= (byte)'9')
        {
            i = SkipDigits(lexeme, i);
        }
        else
        {
            return false;
        }

        var integerEnd = i;
        var fractionStart = i;
        var fractionEnd = i;
        if (i < length && lexeme[i] == (byte)'.')
        {
            fractionStart = i + 1;
            fractionEnd = SkipDigits(lexeme, fractionStart);
            if (fractionEnd == fractionStart)
            {
                return false;
            }

            i = fractionEnd;
        }

        long exponent = 0;
        if (i < length && (lexeme[i] == (byte)'e' || lexeme[i] == (byte)'E'))
        {
            i++;
            var exponentNegative = false;
            if (i < length && (lexeme[i] == (byte)'+' || lexeme[i] == (byte)'-'))
            {
                exponentNegative = lexeme[i] == (byte)'-';
                i++;
            }

            var exponentStart = i;
            for (; i < length && IsDigit(lexeme[i]); i++)
            {
                if (exponent < ExponentSaturation)
                {
                    exponent = (exponent * 10) + (lexeme[i] - (byte)'0');
                }
            }

            if (i == exponentStart)
            {
                return false;
            }

            if (exponentNegative)
            {
                exponent = -exponent;
            }
        }

        if (i != length)
        {
            return false;
        }

        // Significant digits of the integer and fraction parts as one sequence: value = 0.d1d2d3... * 10^position. Each
        // buffer has one slot past the digits it keeps, for the sticky digit.
        Span<byte> digits = stackalloc byte[ShortKeptDigits + 1];
        if (!Collect(lexeme, integerStart, integerEnd, fractionStart, fractionEnd, digits, foldBeyond: false, out var digitCount, out var sticky, out var firstSignificant))
        {
            digits = stackalloc byte[MaxKeptDigits + 1];
            Collect(lexeme, integerStart, integerEnd, fractionStart, fractionEnd, digits, foldBeyond: true, out digitCount, out sticky, out firstSignificant);
        }

        if (firstSignificant < 0)
        {
            bits = format.Zero(negative);
            return true;
        }

        if (sticky)
        {
            digits[digitCount++] = 1;
        }
        else
        {
            while (digits[digitCount - 1] == 0)
            {
                digitCount--;
            }
        }

        var position = (integerEnd - integerStart) - firstSignificant + exponent;
        if (position > MaxDecimalMagnitude)
        {
            return false;
        }

        if (position < -MaxDecimalMagnitude)
        {
            bits = format.Zero(negative);
            return true;
        }

        // value = D * 10^decimalExponent, with D the kept digits as an integer.
        var decimalExponent = (int)position - digitCount;
        digits = digits.Slice(0, digitCount);

        if (allowFastPath && digitCount <= 19 && decimalExponent >= -MaxFastFractionDigits && decimalExponent < PowersOfTen.Length)
        {
            return TryRoundShort(negative, ToUInt64(digits), decimalExponent, format, out bits);
        }

        var numerator = ToBigInteger(digits);
        var denominator = BigInteger.One;
        if (decimalExponent >= 0)
        {
            numerator *= BigInteger.Pow(10, decimalExponent);
        }
        else
        {
            denominator = BigInteger.Pow(10, -decimalExponent);
        }

        return TryRoundRatio(negative, numerator, denominator, format, out bits);
    }

    /// <summary>
    /// Collects the significant digits of the integer and fraction parts into all but the last slot of
    /// <paramref name="digits"/>, with the index of the first in the whole digit sequence, or -1 when every digit is zero.
    /// Returns false when a digit does not fit, unless <paramref name="foldBeyond"/>, which folds every non-zero digit
    /// past the slots into <paramref name="sticky"/> instead (see <see cref="MaxKeptDigits"/>).
    /// </summary>
    private static bool Collect(
        ReadOnlySpan<byte> lexeme, int integerStart, int integerEnd, int fractionStart, int fractionEnd, Span<byte> digits, bool foldBeyond,
        out int digitCount, out bool sticky, out long firstSignificant)
    {
        var kept = digits.Length - 1;
        digitCount = 0;
        sticky = false;
        firstSignificant = -1;
        long sequenceIndex = 0;
        for (var j = integerStart; j < fractionEnd; j++)
        {
            if (j == integerEnd)
            {
                j = fractionStart - 1;
                continue;
            }

            var digit = (byte)(lexeme[j] - (byte)'0');
            if (firstSignificant < 0)
            {
                if (digit == 0)
                {
                    sequenceIndex++;
                    continue;
                }

                firstSignificant = sequenceIndex;
            }

            if (digitCount < kept)
            {
                digits[digitCount++] = digit;
            }
            else if (!foldBeyond)
            {
                return false;
            }
            else if (digit != 0)
            {
                sticky = true;
            }

            sequenceIndex++;
        }

        return true;
    }

    /// <summary>
    /// Rounds significand * 10^decimalExponent exactly with 128-bit integers, for a non-zero significand below
    /// 10^19 and -<see cref="MaxFastFractionDigits"/> &lt;= decimalExponent &lt;= 19. Both bounds keep every
    /// such value a normal number of either format or an overflow, never a subnormal.
    /// </summary>
    private static bool TryRoundShort(bool negative, ulong significand, int decimalExponent, BinaryFormat format, out ulong bits)
    {
        if (decimalExponent >= 0)
        {
            return TryRound(negative, Fixed128.Multiply(significand, PowersOfTen[decimalExponent]), inexact: false, 0, format, out bits);
        }

        // value = significand * 2^shift / 5^n * 2^(-n - shift). With L the significand's bit length and
        // 5^n < 2^B, the quotient exceeds 2^(L - 1 + shift - B) >= 2^Precision, so it has more than Precision
        // bits, and the shifted significand stays below 2^max(L, Precision + 1 + B) <= 2^117. Since
        // floor(floor(x / a) / b) == floor(x / (a * b)) and x / (a * b) is exact only when both steps are,
        // dividing by 5^n in 32-bit pieces gives the same quotient and the same inexact flag as one division.
        var n = -decimalExponent;
        var shift = Math.Max(0, format.Precision + 1 + BinaryFormat.BitLength(PowersOfFive[n]) - BinaryFormat.BitLength(significand));
        var shifted = Fixed128.TryShiftLeft(new Fixed128(0, significand), shift, out var quotient);
        Debug.Assert(shifted, "The shifted significand is below 2^117.");
        var inexact = false;
        for (var remaining = n; remaining > 0; remaining -= MaxFivePowerChunk)
        {
            var chunk = Math.Min(remaining, MaxFivePowerChunk);
            inexact |= Fixed128.DivRem(quotient, (uint)PowersOfFive[chunk], out quotient) != 0;
        }

        return TryRound(negative, quotient, inexact, -n - shift, format, out bits);
    }

    /// <summary>
    /// Rounds (value + delta) * 2^exponent half to even, where delta is 0 when <paramref name="inexact"/> is false
    /// and strictly between 0 and 1 otherwise. An inexact value must have more than Precision bits, so delta only
    /// ever decides between the two neighbours as a sticky bit below the rounding bit.
    /// </summary>
    private static bool TryRound(bool negative, Fixed128 value, bool inexact, int exponent, BinaryFormat format, out ulong bits)
    {
        var length = value.BitLength;
        var precision = format.Precision;
        if (length <= precision)
        {
            Debug.Assert(!inexact, "An inexact quotient has more than Precision bits.");
            return format.TryCompose(negative, value.Low << (precision - length), exponent + length - precision, out bits);
        }

        var shift = length - precision;
        var significand = value.ShiftRight(shift).Low;
        var roundingBit = (value.ShiftRight(shift - 1).Low & 1) != 0;
        var belowRoundingBit = inexact || !value.LowBitsAreZero(shift - 1);
        if (roundingBit && (belowRoundingBit || (significand & 1) != 0))
        {
            significand++;
            if (significand >> precision != 0)
            {
                significand >>= 1;
                shift++;
            }
        }

        return format.TryCompose(negative, significand, exponent + shift, out bits);
    }

    /// <summary>
    /// Rounds the positive ratio numerator / denominator exactly: finds the binary exponent k that leaves a
    /// Precision-bit quotient (or the subnormal exponent), then rounds the quotient by comparing twice the
    /// remainder with the divisor.
    /// </summary>
    private static bool TryRoundRatio(bool negative, BigInteger numerator, BigInteger denominator, BinaryFormat format, out ulong bits)
    {
        var precision = format.Precision;

        // The quotient numerator / (denominator * 2^k) then has Precision or Precision + 1 bits.
        var exponent = Math.Max(
            BinaryFormat.BitLength(numerator) - BinaryFormat.BitLength(denominator) - precision,
            format.MinExponent);

        var quotient = Divide(numerator, denominator, exponent, out var remainder, out var divisor);
        if (BinaryFormat.BitLength(quotient) > precision)
        {
            exponent++;
            quotient = Divide(numerator, denominator, exponent, out remainder, out divisor);
        }

        var comparison = (remainder << 1).CompareTo(divisor);
        if (comparison > 0 || (comparison == 0 && !quotient.IsEven))
        {
            quotient += BigInteger.One;
            if (BinaryFormat.BitLength(quotient) > precision)
            {
                quotient >>= 1;
                exponent++;
            }
        }

        return format.TryCompose(negative, (ulong)quotient, exponent, out bits);
    }

    private static BigInteger Divide(BigInteger numerator, BigInteger denominator, int exponent, out BigInteger remainder, out BigInteger divisor)
    {
        if (exponent >= 0)
        {
            divisor = denominator << exponent;
            return BigInteger.DivRem(numerator, divisor, out remainder);
        }

        divisor = denominator;
        return BigInteger.DivRem(numerator << -exponent, divisor, out remainder);
    }

    private static ulong[] CreatePowersOfFive(int maxExponent)
    {
        var powers = new ulong[maxExponent + 1];
        powers[0] = 1;
        for (var i = 1; i <= maxExponent; i++)
        {
            powers[i] = powers[i - 1] * 5;
        }

        return powers;
    }

    private static ulong ToUInt64(ReadOnlySpan<byte> digits)
    {
        ulong value = 0;
        foreach (var digit in digits)
        {
            value = (value * 10) + digit;
        }

        return value;
    }

    private static BigInteger ToBigInteger(ReadOnlySpan<byte> digits)
    {
        const int ChunkDigits = 9;
        var value = BigInteger.Zero;
        var index = 0;
        while (index < digits.Length)
        {
            var count = Math.Min(ChunkDigits, digits.Length - index);
            uint chunk = 0;
            for (var j = 0; j < count; j++)
            {
                chunk = (chunk * 10) + digits[index + j];
            }

            value = (value * (uint)PowersOfTen[count]) + chunk;
            index += count;
        }

        return value;
    }

    private static int SkipDigits(ReadOnlySpan<byte> lexeme, int index)
    {
        while (index < lexeme.Length && IsDigit(lexeme[index]))
        {
            index++;
        }

        return index;
    }

    private static bool IsDigit(byte value) => value >= (byte)'0' && value <= (byte)'9';
}

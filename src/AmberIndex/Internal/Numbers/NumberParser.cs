using System;
using System.Numerics;

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// Converts an RFC 8259 number lexeme to the correctly rounded (round half to even) bits of a binary format.
/// Only integer arithmetic is used, so the result cannot depend on how a runtime evaluates floating point.
/// </summary>
internal static class NumberParser
{
    // A tie between two adjacent doubles needs at most 768 significant digits to write exactly (floats far fewer).
    // Digits after the 800th can only move the value off such a tie, so they are folded into one sticky digit.
    private const int MaxKeptDigits = 800;

    // Every lexeme whose value is 10^400 or more overflows, and every one below 10^-400 underflows to zero, in both
    // formats; the limit keeps the big-integer work bounded for any input.
    private const int MaxDecimalMagnitude = 400;

    // Above int.MaxValue + MaxDecimalMagnitude: position adds the integer digit count and subtracts the leading-zero
    // count (each up to about 2.1e9 for a 2 GB lexeme), so a smaller cap could let "0.<1e9 zeros>1e<huge>" saturate
    // and land below -MaxDecimalMagnitude, reading as zero instead of overflowing.
    private const long ExponentSaturation = 100_000_000_000_000L;

    private static readonly ulong[] PowersOfTen =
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
    public static bool TryParse(ReadOnlySpan<byte> lexeme, BinaryFormat format, out ulong bits)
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

        // Significant digits of the integer and fraction parts as one sequence: value = 0.d1d2d3... * 10^position.
        Span<byte> digits = stackalloc byte[MaxKeptDigits + 1];
        var digitCount = 0;
        var sticky = false;
        long firstSignificant = -1;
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

            if (digitCount < MaxKeptDigits)
            {
                digits[digitCount++] = digit;
            }
            else if (digit != 0)
            {
                sticky = true;
            }

            sequenceIndex++;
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

        if (digitCount <= 19 && decimalExponent >= 0 && decimalExponent < PowersOfTen.Length)
        {
            var significand = ToUInt64(digits);
            var power = PowersOfTen[decimalExponent];
            if (significand <= ulong.MaxValue / power)
            {
                return TryRoundInteger(negative, significand * power, format, out bits);
            }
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

    /// <summary>Rounds a non-zero integer that fits in 64 bits, without big-integer arithmetic.</summary>
    private static bool TryRoundInteger(bool negative, ulong value, BinaryFormat format, out ulong bits)
    {
        var length = BinaryFormat.BitLength(value);
        var precision = format.Precision;
        if (length <= precision)
        {
            return format.TryCompose(negative, value << (precision - length), length - precision, out bits);
        }

        var shift = length - precision;
        var significand = value >> shift;
        var remainder = value & ((1UL << shift) - 1);
        var half = 1UL << (shift - 1);
        if (remainder > half || (remainder == half && (significand & 1) != 0))
        {
            significand++;
            if (significand >> precision != 0)
            {
                significand >>= 1;
                shift++;
            }
        }

        return format.TryCompose(negative, significand, shift, out bits);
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

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// An unsigned 128-bit integer for the parser's fast path (System.UInt128 is missing on netstandard2.0). Every
/// operation is exact: one whose result does not fit returns false instead of wrapping, so the fast path either
/// computes exactly the integers the <see cref="System.Numerics.BigInteger"/> path computes or reports that it cannot.
/// </summary>
internal readonly struct Fixed128
{
    public Fixed128(ulong high, ulong low)
    {
        High = high;
        Low = low;
    }

    public ulong High { get; }

    public ulong Low { get; }

    public int BitLength => High != 0 ? 64 + BinaryFormat.BitLength(High) : BinaryFormat.BitLength(Low);

    /// <summary>The full product of two 64-bit integers, which always fits.</summary>
    public static Fixed128 Multiply(ulong left, ulong right)
    {
#if NET
        var high = System.Math.BigMul(left, right, out var low);
        return new Fixed128(high, low);
#else
        ulong leftLow = (uint)left, leftHigh = left >> 32, rightLow = (uint)right, rightHigh = right >> 32;
        var lowLow = leftLow * rightLow;
        var highLow = leftHigh * rightLow;
        var lowHigh = leftLow * rightHigh;

        // At most 3 * (2^32 - 1) + (2^32 - 1)^2 < 2^64, so the middle column cannot carry out.
        var middle = (lowLow >> 32) + (uint)highLow + lowHigh;
        return new Fixed128((leftHigh * rightHigh) + (highLow >> 32) + (middle >> 32), (middle << 32) | (uint)lowLow);
#endif
    }

    public static bool TryShiftLeft(Fixed128 value, int count, out Fixed128 result)
    {
        var length = value.BitLength;
        if (length == 0 || count == 0)
        {
            result = value;
            return true;
        }

        if (length + count > 128)
        {
            result = default;
            return false;
        }

        result = count >= 64
            ? new Fixed128(value.Low << (count - 64), 0)
            : new Fixed128((value.High << count) | (value.Low >> (64 - count)), value.Low << count);
        return true;
    }

    /// <summary>Shifts right by 0 to 127 bits, discarding the bits shifted out.</summary>
    public Fixed128 ShiftRight(int count)
    {
        if (count == 0)
        {
            return this;
        }

        return count >= 64
            ? new Fixed128(0, High >> (count - 64))
            : new Fixed128(High >> count, (Low >> count) | (High << (64 - count)));
    }

    /// <summary>True when the low <paramref name="count"/> bits (0 to 128) are all zero.</summary>
    public bool LowBitsAreZero(int count)
    {
        if (count >= 128)
        {
            return (High | Low) == 0;
        }

        if (count >= 64)
        {
            return Low == 0 && (High & ((1UL << (count - 64)) - 1)) == 0;
        }

        return (Low & ((1UL << count) - 1)) == 0;
    }

    /// <summary>
    /// Divides by a non-zero 32-bit divisor, one 32-bit limb at a time so every step is a 64-by-64-bit division,
    /// and returns the remainder.
    /// </summary>
    public static uint DivRem(Fixed128 dividend, uint divisor, out Fixed128 quotient)
    {
        if (dividend.High == 0)
        {
            var q = dividend.Low / divisor;
            quotient = new Fixed128(0, q);
            return (uint)(dividend.Low - (q * divisor));
        }

        // Each partial dividend is (remainder << 32) | limb with remainder < divisor < 2^32, so it fits in 64 bits.
        var n3 = dividend.High >> 32;
        var q3 = n3 / divisor;
        var n2 = ((n3 - (q3 * divisor)) << 32) | (uint)dividend.High;
        var q2 = n2 / divisor;
        var n1 = ((n2 - (q2 * divisor)) << 32) | (dividend.Low >> 32);
        var q1 = n1 / divisor;
        var n0 = ((n1 - (q1 * divisor)) << 32) | (uint)dividend.Low;
        var q0 = n0 / divisor;
        quotient = new Fixed128((q3 << 32) | q2, (q1 << 32) | q0);
        return (uint)(n0 - (q0 * divisor));
    }
}

using System.Diagnostics;
using System.Numerics;

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// The shape of an IEEE 754 binary format, so one parser and one formatter serve both <c>double</c> and
/// <c>float</c>. A finite value is <c>m * 2^k</c> with an integer significand <c>m</c> of at most
/// <see cref="Precision"/> bits and <see cref="MinExponent"/> &lt;= k &lt;= <see cref="MaxExponent"/>.
/// </summary>
internal sealed class BinaryFormat
{
    public static readonly BinaryFormat Double = new(precision: 53, exponentBits: 11);

    public static readonly BinaryFormat Single = new(precision: 24, exponentBits: 8);

    private BinaryFormat(int precision, int exponentBits)
    {
        Precision = precision;
        FractionBits = precision - 1;
        ExponentBias = (1 << (exponentBits - 1)) - 1;
        BiasedExponentMask = (1UL << exponentBits) - 1;
        SignBit = 1UL << (FractionBits + exponentBits);
        HiddenBit = 1UL << FractionBits;
        MinExponent = 1 - ExponentBias - FractionBits;
        MaxExponent = ExponentBias - FractionBits;
    }

    /// <summary>Significand bits including the hidden bit (53 or 24).</summary>
    public int Precision { get; }

    public int FractionBits { get; }

    public int ExponentBias { get; }

    public ulong BiasedExponentMask { get; }

    public ulong SignBit { get; }

    /// <summary>The smallest normal significand, <c>2^(Precision - 1)</c>.</summary>
    public ulong HiddenBit { get; }

    /// <summary>The exponent of every subnormal and of the smallest normals (-1074 or -149).</summary>
    public int MinExponent { get; }

    /// <summary>The exponent of the largest finite values (971 or 104).</summary>
    public int MaxExponent { get; }

    public bool IsFinite(ulong bits) => ((bits >> FractionBits) & BiasedExponentMask) != BiasedExponentMask;

    /// <summary>Splits finite bits into sign, integer significand and binary exponent.</summary>
    public void Decompose(ulong bits, out bool negative, out ulong significand, out int exponent)
    {
        negative = (bits & SignBit) != 0;
        var biased = (int)((bits >> FractionBits) & BiasedExponentMask);
        var fraction = bits & (HiddenBit - 1);
        if (biased == 0)
        {
            significand = fraction;
            exponent = MinExponent;
        }
        else
        {
            significand = fraction | HiddenBit;
            exponent = biased - ExponentBias - FractionBits;
        }
    }

    /// <summary>
    /// Builds the bits of <paramref name="significand"/> * 2^<paramref name="exponent"/>. The significand is either
    /// normalized (exactly <see cref="Precision"/> bits) or subnormal (fewer bits at <see cref="MinExponent"/>).
    /// Returns false when the value is beyond the finite range.
    /// </summary>
    public bool TryCompose(bool negative, ulong significand, int exponent, out ulong bits)
    {
        Debug.Assert(exponent >= MinExponent, "Callers round to at least the subnormal exponent.");
        if (exponent > MaxExponent)
        {
            bits = 0;
            return false;
        }

        var sign = negative ? SignBit : 0;
        if (significand < HiddenBit)
        {
            bits = sign | significand;
        }
        else
        {
            var biased = (ulong)(exponent + ExponentBias + FractionBits);
            bits = sign | (biased << FractionBits) | (significand - HiddenBit);
        }

        return true;
    }

    public ulong Zero(bool negative) => negative ? SignBit : 0;

    public static int BitLength(ulong value)
    {
#if NET
        return 64 - BitOperations.LeadingZeroCount(value);
#else
        var length = 0;
        for (var step = 32; step > 0; step >>= 1)
        {
            if (value >> step != 0)
            {
                value >>= step;
                length += step;
            }
        }

        return length + (int)value;
#endif
    }

    /// <summary>The number of bits of a non-negative <see cref="BigInteger"/> (0 for zero).</summary>
    public static int BitLength(BigInteger value)
    {
#if NET
        return (int)value.GetBitLength();
#else
        var bytes = value.ToByteArray();
        var top = bytes.Length - 1;
        while (top > 0 && bytes[top] == 0)
        {
            top--;
        }

        return (top * 8) + BitLength(bytes[top]);
#endif
    }
}

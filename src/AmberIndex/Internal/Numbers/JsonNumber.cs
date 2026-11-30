using System;
#if !NET
using System.Runtime.InteropServices;
#endif

namespace AmberIndex.Internal.Numbers;

/// <summary>
/// The one number parser and formatter AmberIndex uses on every target (D-08). The runtime's own number code is
/// never called: .NET Framework, Mono and System.Text.Json's netstandard2.0 build parse and format differently from
/// net10.0 (non-shortest output, <c>-0</c> read as +0, overflow throwing, long mantissas misrounded).
/// </summary>
internal static class JsonNumber
{
    /// <summary>
    /// Parses an RFC 8259 number lexeme to the nearest <see cref="double"/> (round half to even). <c>-0</c> gives
    /// negative zero and values too small for a double give a signed zero.
    /// </summary>
    /// <returns>False when the bytes are not a JSON number, or when the value is beyond the finite double range.</returns>
    public static bool TryParseDouble(ReadOnlySpan<byte> utf8Lexeme, out double value)
    {
        if (NumberParser.TryParse(utf8Lexeme, BinaryFormat.Double, out var bits))
        {
            value = BitConverter.Int64BitsToDouble(unchecked((long)bits));
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Parses an RFC 8259 number lexeme straight to the nearest <see cref="float"/>, never through
    /// <see cref="double"/>, which could round twice and land on the wrong neighbour.
    /// </summary>
    /// <returns>False when the bytes are not a JSON number, or when the value is beyond the finite float range.</returns>
    public static bool TryParseSingle(ReadOnlySpan<byte> utf8Lexeme, out float value)
    {
        if (NumberParser.TryParse(utf8Lexeme, BinaryFormat.Single, out var bits))
        {
            value = UInt32BitsToSingle((uint)bits);
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Writes the shortest decimal that parses back to <paramref name="value"/>, laid out like ECMAScript
    /// <c>Number::toString</c> (<c>0.1</c>, <c>100</c>, <c>1e+21</c>, <c>1.5e-7</c>). Negative zero is written <c>0</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or an infinity, which JSON cannot represent.</exception>
    public static string FormatDouble(double value)
    {
        var bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        if (!BinaryFormat.Double.IsFinite(bits))
        {
            throw NotFinite(nameof(value), value);
        }

        return ShortestFormatter.Format(bits, BinaryFormat.Double);
    }

    /// <summary>
    /// Writes the shortest decimal that parses back to <paramref name="value"/> as a <see cref="float"/>
    /// (<c>0.1f</c> gives <c>0.1</c>), in the same layout as <see cref="FormatDouble"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or an infinity, which JSON cannot represent.</exception>
    public static string FormatSingle(float value)
    {
        var bits = SingleToUInt32Bits(value);
        if (!BinaryFormat.Single.IsFinite(bits))
        {
            throw NotFinite(nameof(value), value);
        }

        return ShortestFormatter.Format(bits, BinaryFormat.Single);
    }

    private static ArgumentOutOfRangeException NotFinite(string parameterName, object value) =>
        new(parameterName, value, "JSON numbers cannot be NaN or infinite (RFC 8259 section 6).");

#if NET
    private static uint SingleToUInt32Bits(float value) => BitConverter.SingleToUInt32Bits(value);

    private static float UInt32BitsToSingle(uint bits) => BitConverter.UInt32BitsToSingle(bits);
#else
    private static uint SingleToUInt32Bits(float value) => new SingleBits { Single = value }.Bits;

    private static float UInt32BitsToSingle(uint bits) => new SingleBits { Bits = bits }.Single;

    // netstandard2.0 has no BitConverter.SingleToInt32Bits; an overlapping field reinterprets the bits without unsafe code.
    [StructLayout(LayoutKind.Explicit)]
    private struct SingleBits
    {
        [FieldOffset(0)]
        public float Single;

        [FieldOffset(0)]
        public uint Bits;
    }
#endif
}

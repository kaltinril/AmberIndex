using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace AmberIndex.Tests.Numbers;

/// <summary>Bit-pattern and lexeme helpers shared by the number tests; identical on net10.0 and net48.</summary>
internal static class NumberBits
{
    public static ulong Of(double value) => unchecked((ulong)BitConverter.DoubleToInt64Bits(value));

    // BitConverter.SingleToInt32Bits is missing on .NET Framework.
    public static uint Of(float value) => BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);

    public static double ToDouble(ulong bits) => BitConverter.Int64BitsToDouble(unchecked((long)bits));

    public static float ToSingle(uint bits) => BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);

    public static string Hex(ulong bits) => "0x" + bits.ToString("X16", CultureInfo.InvariantCulture);

    public static string Hex(uint bits) => "0x" + bits.ToString("X8", CultureInfo.InvariantCulture);

    public static byte[] Utf8(string lexeme) => Encoding.UTF8.GetBytes(lexeme);

    /// <summary>
    /// The exact decimal expansion of <paramref name="mantissa"/> * 2^<paramref name="exponent"/>, for building
    /// halfway lexemes too long to write by hand. Only the input is computed; expected bits stay literal.
    /// </summary>
    public static string ExactBinary(BigInteger mantissa, int exponent)
    {
        if (exponent >= 0)
        {
            return (mantissa << exponent).ToString(CultureInfo.InvariantCulture);
        }

        // m * 2^-n = m * 5^n / 10^n.
        var digits = (mantissa * BigInteger.Pow(5, -exponent)).ToString(CultureInfo.InvariantCulture);
        var fractionLength = -exponent;
        if (digits.Length <= fractionLength)
        {
            return "0." + new string('0', fractionLength - digits.Length) + digits;
        }

        return digits.Substring(0, digits.Length - fractionLength) + "." + digits.Substring(digits.Length - fractionLength);
    }
}

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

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
            value = BitConverter.UInt32BitsToSingle((uint)bits);
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// The <see cref="float"/> a lexeme already parsed to a finite <see cref="double"/> reads as: the nearest float, parsed
    /// from the lexeme itself (<see cref="TryParseSingle"/>, so it is rounded once), or, beyond the finite float range, the
    /// infinity the double converts to.
    /// </summary>
    public static float SingleOf(ReadOnlySpan<byte> utf8Lexeme, double value) =>
        TryParseSingle(utf8Lexeme, out var single) ? single : (float)value;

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
        var bits = BitConverter.SingleToUInt32Bits(value);
        if (!BinaryFormat.Single.IsFinite(bits))
        {
            throw NotFinite(nameof(value), value);
        }

        return ShortestFormatter.Format(bits, BinaryFormat.Single);
    }

    /// <summary>The UTF-8 JSON text of <see cref="FormatDouble"/>, ready to splice into a document.</summary>
    /// <returns>False, with <paramref name="utf8"/> null, when <paramref name="value"/> is NaN or an infinity, which JSON cannot represent.</returns>
    public static bool TryFormatDoubleUtf8(double value, [NotNullWhen(true)] out byte[]? utf8) =>
        TryFormatUtf8(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)), BinaryFormat.Double, out utf8);

    /// <summary>The UTF-8 JSON text of <see cref="FormatSingle"/> (float-shortest digits), ready to splice into a document.</summary>
    /// <returns>False, with <paramref name="utf8"/> null, when <paramref name="value"/> is NaN or an infinity, which JSON cannot represent.</returns>
    public static bool TryFormatSingleUtf8(float value, [NotNullWhen(true)] out byte[]? utf8) =>
        TryFormatUtf8(BitConverter.SingleToUInt32Bits(value), BinaryFormat.Single, out utf8);

    /// <summary>
    /// The UTF-8 JSON text of an integer: its plain decimal digits, every digit kept. For an integer that is exact in a
    /// <see cref="double"/> (every <see cref="int"/>, and every <see cref="long"/> up to 2^53 in magnitude) this is the
    /// same text <see cref="TryFormatDoubleUtf8"/> writes for the same value.
    /// </summary>
    public static byte[] FormatInt64Utf8(long value) => Ascii(value.ToString(CultureInfo.InvariantCulture));

    private static bool TryFormatUtf8(ulong bits, BinaryFormat format, [NotNullWhen(true)] out byte[]? utf8)
    {
        if (!format.IsFinite(bits))
        {
            utf8 = null;
            return false;
        }

        utf8 = Ascii(ShortestFormatter.Format(bits, format));
        return true;
    }

    // Number text is ASCII, so each char is one UTF-8 byte; anything else is a bug, never to be truncated into a file.
    private static byte[] Ascii(string text)
    {
        var bytes = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c >= 0x80)
            {
                throw new InvalidOperationException("Number text must be ASCII.");
            }

            bytes[i] = (byte)c;
        }

        return bytes;
    }

    private static ArgumentOutOfRangeException NotFinite(string parameterName, object value) =>
        new(parameterName, value, "JSON numbers cannot be NaN or infinite (RFC 8259 section 6).");
}

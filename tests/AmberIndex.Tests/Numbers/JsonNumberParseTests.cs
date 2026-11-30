using System.Numerics;
using AmberIndex.Internal.Numbers;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// Golden tables for the in-repo number parser (D-08). Every target asserts the same committed IEEE bits, so a
/// target whose result differs fails on that target. The bits were produced once with .NET 10's correctly rounded
/// <c>double.Parse</c>/<c>float.Parse</c> as an oracle and reviewed; the oracle is never called here.
/// </summary>
public sealed class JsonNumberParseTests
{
    public static TheoryData<string, ulong> DoubleRows => new()
    {
        { "0", 0x0000000000000000UL },
        { "-0", 0x8000000000000000UL },
        { "-0.0", 0x8000000000000000UL },
        { "0e400", 0x0000000000000000UL },
        { "-0e-400", 0x8000000000000000UL },
        { "1", 0x3FF0000000000000UL },
        { "-1", 0xBFF0000000000000UL },
        { "1.0", 0x3FF0000000000000UL },
        { "1.50", 0x3FF8000000000000UL },
        { "140", 0x4061800000000000UL },
        { "16.6", 0x403099999999999AUL },
        { "0.1", 0x3FB999999999999AUL },
        { "0.2", 0x3FC999999999999AUL },
        { "0.3", 0x3FD3333333333333UL },
        { "0.30000000000000004", 0x3FD3333333333334UL },
        { "3.141592653589793", 0x400921FB54442D18UL },
        { "1e2", 0x4059000000000000UL },
        { "1E2", 0x4059000000000000UL },
        { "1e+2", 0x4059000000000000UL },
        { "1e-7", 0x3E7AD7F29ABCAF48UL },
        { "1E-7", 0x3E7AD7F29ABCAF48UL },
        { "1e-6", 0x3EB0C6F7A0B5ED8DUL },
        { "0.000001234", 0x3EB4B3FD5942CD96UL },
        { "0.0000000000000000000000000000000000001", 0x3841039D428A8B8FUL },
        { "1e21", 0x444B1AE4D6E2EF50UL },
        { "1e23", 0x44B52D02C7E14AF6UL },
        { "100000000000000000000000", 0x44B52D02C7E14AF6UL },
        { "123456789012345678901234567890", 0x45F8EE90FF6C373EUL },
        { "12345678901234567890123", 0x4484EA15B273B38AUL },
        { "18446744073709551615", 0x43F0000000000000UL },
        { "18446744073709551616", 0x43F0000000000000UL },
        { "-3.123456789123456789", 0xC008FCD6E9BE090BUL },
        { "8.98846567431158e307", 0x7FE0000000000000UL },

        // 2^53 neighbourhood: odd integers are exact ties that round to the even mantissa.
        { "9007199254740992", 0x4340000000000000UL },
        { "9007199254740993", 0x4340000000000000UL },
        { "9007199254740994", 0x4340000000000001UL },
        { "9007199254740995", 0x4340000000000002UL },
        { "9007199254740993.0000000000000000001", 0x4340000000000001UL },
        { "4503599627370496.5", 0x4330000000000000UL },
        { "4503599627370497.5", 0x4330000000000002UL },

        // 1 + 2^-53 is the exact halfway point between 1 and the next double.
        { "1.00000000000000011102230246251565404236316680908203125", 0x3FF0000000000000UL },
        { "1.00000000000000011102230246251565404236316680908203126", 0x3FF0000000000001UL },
        { "1.00000000000000011102230246251565404236316680908203124", 0x3FF0000000000000UL },

        // Range ends, subnormals and underflow.
        { "1.7976931348623157e308", 0x7FEFFFFFFFFFFFFFUL },
        { "1.7976931348623157e+308", 0x7FEFFFFFFFFFFFFFUL },
        { "1.7976931348623158e308", 0x7FEFFFFFFFFFFFFFUL },
        { "2.2250738585072011e-308", 0x000FFFFFFFFFFFFFUL },
        { "2.2250738585072012e-308", 0x0010000000000000UL },
        { "2.2250738585072014e-308", 0x0010000000000000UL },
        { "5e-324", 0x0000000000000001UL },
        { "4.9e-324", 0x0000000000000001UL },
        { "2.4703282292062327e-324", 0x0000000000000000UL },
        { "2.4703282292062328e-324", 0x0000000000000001UL },
        { "1e-400", 0x0000000000000000UL },
        { "-1e-400", 0x8000000000000000UL },
        { "1e-99999999999999999999", 0x0000000000000000UL },
        { "0e99999999999999999999", 0x0000000000000000UL },

        // Exponents may have leading zeros; only the integer part may not.
        { "1e05", 0x40F86A0000000000UL },
        { "1E-005", 0x3EE4F8B588E368F1UL },
        { "-0e0", 0x8000000000000000UL },
    };

    public static TheoryData<string, ulong> LongDoubleRows => new()
    {
        // 2^-1075, half the smallest subnormal, written exactly: a tie that rounds to even (zero).
        { NumberBits.ExactBinary(1, -1075), 0x0000000000000000UL },
        { "-" + NumberBits.ExactBinary(1, -1075), 0x8000000000000000UL },
        { NumberBits.ExactBinary(1, -1075) + "1", 0x0000000000000001UL },

        // 3 * 2^-1075 lies halfway between the first and second subnormals: rounds to the even one.
        { NumberBits.ExactBinary(3, -1075), 0x0000000000000002UL },

        // Ties in the smallest normal binade, written exactly with 768 significant digits (the most any tie between
        // two doubles needs): (2^53 - 0.5) * 2^-1074 rounds up to 2^-1021, (2^53 - 1.5) * 2^-1074 down to the even
        // significand 2^53 - 2. Keeping fewer digits would drop the final 5 and round the first one down.
        { NumberBits.ExactBinary((BigInteger.One << 54) - 1, -1075), 0x0020000000000000UL },
        { NumberBits.ExactBinary((BigInteger.One << 54) - 3, -1075), 0x001FFFFFFFFFFFFEUL },

        // Digits far beyond the 800 the parser keeps still decide a tie.
        { "1.00000000000000011102230246251565404236316680908203125" + new string('0', 900), 0x3FF0000000000000UL },
        { "1.00000000000000011102230246251565404236316680908203125" + new string('0', 900) + "1", 0x3FF0000000000001UL },
        { "1." + new string('0', 1000) + "1", 0x3FF0000000000000UL },

        // Leading and trailing zeros that cancel a large exponent.
        { "0." + new string('0', 399) + "1e400", 0x3FF0000000000000UL },
        { "1" + new string('0', 400) + "e-400", 0x3FF0000000000000UL },
        { "0." + new string('0', 400) + "1", 0x0000000000000000UL },

        // One below the overflow tie 2^1024 - 2^970 still rounds to double.MaxValue.
        { ((BigInteger.One << 1024) - (BigInteger.One << 970) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), 0x7FEFFFFFFFFFFFFFUL },
    };

    public static TheoryData<string> DoubleOverflowRows => new()
    {
        "1.7976931348623159e308",
        "1e309",
        "1e400",
        "1E400",
        "-1e400",
        "1e99999999999999999999",
        "1" + new string('0', 1000),
        // The exact tie between double.MaxValue and 2^1024 rounds to even, which is 2^1024: out of range.
        NumberBits.ExactBinary((BigInteger.One << 54) - 1, 970),
    };

    public static TheoryData<string, uint> SingleRows => new()
    {
        { "0", 0x00000000U },
        { "-0", 0x80000000U },
        { "1", 0x3F800000U },
        { "0.1", 0x3DCCCCCDU },
        { "0.3", 0x3E99999AU },
        { "16.6", 0x4184CCCDU },
        { "1e21", 0x6258D727U },
        { "16777216", 0x4B800000U },
        { "16777217", 0x4B800000U },
        { "16777218", 0x4B800001U },
        { "16777219", 0x4B800002U },
        { "3.4028235e38", 0x7F7FFFFFU },
        { "3.4028234663852886e38", 0x7F7FFFFFU },
        { "3.40282356e38", 0x7F7FFFFFU },
        { "3.4028235677973366e38", 0x7F7FFFFFU },
        { "1.17549435e-38", 0x00800000U },
        { "1.4e-45", 0x00000001U },
        { "7e-46", 0x00000000U },
        { "7.1e-46", 0x00000001U },
        { "1e-50", 0x00000000U },
        { "-1e-50", 0x80000000U },

        // Just below the tie between 1 + 2^-23 and 1 + 2^-22. Through double this would round twice and land on
        // the tie, then on 0x3F800002; parsed directly to float it is 0x3F800001.
        { "1.000000178813934326171874999", 0x3F800001U },
        { "1.000000178813934326171875", 0x3F800002U },
        { "1.000000178813934326171875001", 0x3F800002U },
    };

    public static TheoryData<string, uint> LongSingleRows => new()
    {
        // 2^-150, half the smallest float subnormal: a tie that rounds to zero.
        { NumberBits.ExactBinary(1, -150), 0x00000000U },
        { NumberBits.ExactBinary(1, -150) + "1", 0x00000001U },
        { ((BigInteger.One << 128) - (BigInteger.One << 103) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), 0x7F7FFFFFU },
    };

    public static TheoryData<string> SingleOverflowRows => new()
    {
        "3.4028236e38",
        "1e39",
        "-1e39",
        "1.7976931348623157e308",
        NumberBits.ExactBinary((BigInteger.One << 25) - 1, 103),
    };

    public static TheoryData<string> InvalidRows => new()
    {
        "",
        "-",
        "+1",
        "01",
        "-01",
        "00",
        "0.0.0",
        ".",
        "1.",
        ".5",
        "-.5",
        "1.e5",
        "1e",
        "1E",
        "1e+",
        "1e-",
        "1e5.0",
        "--1",
        "1 2",
        " 1",
        "1 ",
        "1,5",
        "0x10",
        "NaN",
        "Infinity",
        "-Infinity",
        "1f",
        "١",
    };

    [Theory]
    [MemberData(nameof(DoubleRows))]
    [MemberData(nameof(LongDoubleRows))]
    public void TryParseDouble_returns_the_correctly_rounded_bits(string lexeme, ulong expectedBits)
    {
        JsonNumber.TryParseDouble(NumberBits.Utf8(lexeme), out var value).ShouldBeTrue();

        NumberBits.Hex(NumberBits.Of(value)).ShouldBe(NumberBits.Hex(expectedBits));
    }

    [Theory]
    [MemberData(nameof(DoubleOverflowRows))]
    public void TryParseDouble_rejects_a_finite_lexeme_beyond_the_double_range(string lexeme)
    {
        JsonNumber.TryParseDouble(NumberBits.Utf8(lexeme), out _).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(SingleRows))]
    [MemberData(nameof(LongSingleRows))]
    public void TryParseSingle_returns_the_correctly_rounded_bits(string lexeme, uint expectedBits)
    {
        JsonNumber.TryParseSingle(NumberBits.Utf8(lexeme), out var value).ShouldBeTrue();

        NumberBits.Hex(NumberBits.Of(value)).ShouldBe(NumberBits.Hex(expectedBits));
    }

    [Theory]
    [MemberData(nameof(SingleOverflowRows))]
    public void TryParseSingle_rejects_a_finite_lexeme_beyond_the_float_range(string lexeme)
    {
        JsonNumber.TryParseSingle(NumberBits.Utf8(lexeme), out _).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(InvalidRows))]
    public void TryParseDouble_rejects_text_outside_the_json_number_grammar(string lexeme)
    {
        JsonNumber.TryParseDouble(NumberBits.Utf8(lexeme), out _).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(InvalidRows))]
    public void TryParseSingle_rejects_text_outside_the_json_number_grammar(string lexeme)
    {
        JsonNumber.TryParseSingle(NumberBits.Utf8(lexeme), out _).ShouldBeFalse();
    }
}

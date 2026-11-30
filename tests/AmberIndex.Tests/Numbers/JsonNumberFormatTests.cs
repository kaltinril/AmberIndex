using System;
using System.Globalization;
using AmberIndex.Internal.Numbers;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// Golden tables for the in-repo number formatter (D-08): shortest round-trip digits laid out like ECMAScript
/// <c>Number::toString</c>, so the expected text is what <c>JSON.stringify</c> writes for the same value.
/// </summary>
public sealed class JsonNumberFormatTests
{
    public static TheoryData<ulong, string> DoubleRows => new()
    {
        { 0x0000000000000000UL, "0" },
        { 0x8000000000000000UL, "0" },
        { 0x3FF0000000000000UL, "1" },
        { 0x4059000000000000UL, "100" },
        { 0x4061800000000000UL, "140" },
        { 0x3FB999999999999AUL, "0.1" },
        { 0x3FD3333333333333UL, "0.3" },
        { 0x3FF8000000000000UL, "1.5" },
        { 0x4004000000000000UL, "2.5" },
        { 0xC004000000000000UL, "-2.5" },
        { 0x4011666666666666UL, "4.35" },
        { 0x3FD5555555555555UL, "0.3333333333333333" },
        { 0x3FD3333333333334UL, "0.30000000000000004" },
        { 0x400921FB54442D18UL, "3.141592653589793" },
        { 0x430C6BF526340000UL, "1000000000000000" },
        { 0x4341C37937E08000UL, "10000000000000000" },
        { 0x4340000000000000UL, "9007199254740992" },
        { 0x437B69B4BA630F35UL, "123456789012345680" },
        { 0x4415AF1D78B58C40UL, "100000000000000000000" },
        { 0x444B1AE4D6E2EF4FUL, "999999999999999900000" },
        { 0x444B1AE4D6E2EF50UL, "1e+21" },
        { 0x4480F0CF064DD592UL, "1e+22" },
        { 0x44B52D02C7E14AF6UL, "1e+23" },
        { 0x7E41EB2D66005835UL, "1.5e+300" },
        { 0x7FE1CCF385EBC8A0UL, "1e+308" },
        { 0x7FDFFFFFFFFFFFFFUL, "8.988465674311579e+307" },
        { 0x7FEFFFFFFFFFFFFFUL, "1.7976931348623157e+308" },
        { 0xFFEFFFFFFFFFFFFFUL, "-1.7976931348623157e+308" },
        { 0x3EE4F8B588E368F1UL, "0.00001" },
        { 0x3EB0C6F7A0B5ED8DUL, "0.000001" },
        { 0x3EB4B3FD5942CD96UL, "0.000001234" },
        { 0x3EB0000000000000UL, "9.5367431640625e-7" },
        { 0x3EA0C6F7A0B5ED8DUL, "5e-7" },
        { 0x3E7AD7F29ABCAF48UL, "1e-7" },
        { 0xBE7AD7F29ABCAF48UL, "-1e-7" },
        { 0x3E808FFDE1023E12UL, "1.234e-7" },
        { 0x3C36B082C2148B8EUL, "1.23e-18" },
        { 0x0010000000000000UL, "2.2250738585072014e-308" },
        { 0x000FFFFFFFFFFFFFUL, "2.225073858507201e-308" },
        { 0x0000000000000001UL, "5e-324" },
        { 0x8000000000000001UL, "-5e-324" },

        // Powers of two, where the neighbour below is half as far as the one above.
        { 0x3E60000000000000UL, "2.9802322387695312e-8" },
        { 0x2020000000000000UL, "5.966672584960166e-154" },
        { 0x5540000000000000UL, "4.4794894843556084e+102" },
    };

    public static TheoryData<uint, string> SingleRows => new()
    {
        { 0x00000000U, "0" },
        { 0x80000000U, "0" },
        { 0x3F800000U, "1" },
        { 0x3DCCCCCDU, "0.1" },
        { 0x3E99999AU, "0.3" },
        { 0x3EAAAAABU, "0.33333334" },
        { 0x4184CCCDU, "16.6" },
        { 0xC0200000U, "-2.5" },
        { 0x4B800000U, "16777216" },

        // 2097152.75 is exactly halfway between 2097152.7 and 2097152.8; the even last digit wins.
        { 0x4A000003U, "2097152.8" },

        { 0x4CEB79A3U, "123456790" },
        { 0x501502F9U, "10000000000" },
        { 0x6258D727U, "1e+21" },
        { 0x7F7FC99EU, "3.4e+38" },
        { 0x7F7FFFFFU, "3.4028235e+38" },
        { 0x358637BDU, "0.000001" },
        { 0x33D6BF95U, "1e-7" },
        { 0x00800000U, "1.1754944e-38" },
        { 0x00000001U, "1e-45" },
    };

    public static TheoryData<double> NonFiniteDoubles => new() { double.NaN, double.PositiveInfinity, double.NegativeInfinity };

    public static TheoryData<float> NonFiniteSingles => new() { float.NaN, float.PositiveInfinity, float.NegativeInfinity };

    [Theory]
    [MemberData(nameof(DoubleRows))]
    public void FormatDouble_writes_shortest_digits_in_ecmascript_layout(ulong bits, string expected)
    {
        JsonNumber.FormatDouble(NumberBits.ToDouble(bits)).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(SingleRows))]
    public void FormatSingle_writes_shortest_float_digits_in_ecmascript_layout(uint bits, string expected)
    {
        JsonNumber.FormatSingle(NumberBits.ToSingle(bits)).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(NonFiniteDoubles))]
    public void FormatDouble_refuses_values_json_cannot_represent(double value)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => JsonNumber.FormatDouble(value));
    }

    [Theory]
    [MemberData(nameof(NonFiniteSingles))]
    public void FormatSingle_refuses_values_json_cannot_represent(float value)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => JsonNumber.FormatSingle(value));
    }

    [Fact]
    public void Formatting_and_parsing_ignore_the_current_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            JsonNumber.FormatDouble(1.5).ShouldBe("1.5");
            JsonNumber.FormatDouble(1.5e300).ShouldBe("1.5e+300");
            JsonNumber.FormatSingle(16.6f).ShouldBe("16.6");
            JsonNumber.TryParseDouble(NumberBits.Utf8("1.5"), out var parsed).ShouldBeTrue();
            parsed.ShouldBe(1.5);
            JsonNumber.TryParseDouble(NumberBits.Utf8("1,5"), out _).ShouldBeFalse();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}

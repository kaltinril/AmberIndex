using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Numbers;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// The UTF-8 entry points the writer splices into a document (D-08, T03.2.3): the exact JSON number bytes, or a
/// refusal for values JSON cannot represent. C# literals are compiled once, so each input is the same value on
/// every target; rows that carry a negative zero or a long fraction pass bits, because theory data is
/// serialized differently by .NET Framework.
/// </summary>
public sealed class JsonNumberUtf8FormatTests
{
    private const int RandomCount = 20000;
    private const int SubnormalCount = 4000;
    private const int MaxReportedFailures = 10;

    public static TheoryData<int, string> Integers => new()
    {
        { 0, "0" },
        { 140, "140" },
        { -1, "-1" },
        { int.MaxValue, "2147483647" },
        { int.MinValue, "-2147483648" },
    };

    [Fact]
    public void A_float_writes_float_shortest_digits_not_the_digits_of_its_double()
    {
        Utf8Double(0.1f).ShouldBe("0.10000000149011612");
        Utf8Single(0.1f).ShouldBe("0.1");
        Utf8Single(16.6f).ShouldBe("16.6");
    }

    [Fact]
    public void Values_from_1e21_up_use_exponent_notation_with_a_lowercase_e_and_a_plus_sign()
    {
        Utf8Double(1e21).ShouldBe("1e+21");
        Utf8Double(1234567890123456800000.0).ShouldBe("1.2345678901234568e+21");
        Utf8Single(1e21f).ShouldBe("1e+21");
    }

    [Fact]
    public void Values_just_below_1e21_are_written_as_plain_digits()
    {
        Utf8Double(123456789012345680000.0).ShouldBe("123456789012345680000");
        Utf8Double(999999999999999900000.0).ShouldBe("999999999999999900000");
        Utf8Double(100000000000000000000.0).ShouldBe("100000000000000000000");
    }

    [Fact]
    public void Values_from_1e_minus_6_up_are_plain_and_smaller_ones_use_exponent_notation()
    {
        Utf8Double(1e-6).ShouldBe("0.000001");
        Utf8Double(1e-7).ShouldBe("1e-7");
        Utf8Double(-1e-7).ShouldBe("-1e-7");
        Utf8Single(1e-6f).ShouldBe("0.000001");
        Utf8Single(1e-7f).ShouldBe("1e-7");
    }

    [Fact]
    public void Negative_zero_is_written_as_zero()
    {
        Utf8Double(NumberBits.ToDouble(0x8000000000000000UL)).ShouldBe("0");
        Utf8Single(NumberBits.ToSingle(0x80000000U)).ShouldBe("0");
        Utf8Double(0.0).ShouldBe("0");
        Utf8Single(0f).ShouldBe("0");
    }

    [Theory]
    [MemberData(nameof(JsonNumberFormatTests.NonFiniteDoubles), MemberType = typeof(JsonNumberFormatTests))]
    public void TryFormatDoubleUtf8_refuses_values_json_cannot_represent(double value)
    {
        JsonNumber.TryFormatDoubleUtf8(value, out var utf8).ShouldBeFalse();
        utf8.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(JsonNumberFormatTests.NonFiniteSingles), MemberType = typeof(JsonNumberFormatTests))]
    public void TryFormatSingleUtf8_refuses_values_json_cannot_represent(float value)
    {
        JsonNumber.TryFormatSingleUtf8(value, out var utf8).ShouldBeFalse();
        utf8.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(JsonNumberFormatTests.DoubleRows), MemberType = typeof(JsonNumberFormatTests))]
    public void TryFormatDoubleUtf8_writes_the_golden_table(ulong bits, string expected)
    {
        Utf8Double(NumberBits.ToDouble(bits)).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(JsonNumberFormatTests.SingleRows), MemberType = typeof(JsonNumberFormatTests))]
    public void TryFormatSingleUtf8_writes_the_golden_table(uint bits, string expected)
    {
        Utf8Single(NumberBits.ToSingle(bits)).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(Integers))]
    public void FormatInt64Utf8_writes_every_digit_of_an_int(int value, string expected)
    {
        Encoding.UTF8.GetString(JsonNumber.FormatInt64Utf8(value)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(long.MinValue, "-9223372036854775808")]
    [InlineData(long.MaxValue, "9223372036854775807")]
    [InlineData(9007199254740993L, "9007199254740993")]
    public void FormatInt64Utf8_writes_every_digit_of_a_long_even_beyond_double_precision(long value, string expected)
    {
        Encoding.UTF8.GetString(JsonNumber.FormatInt64Utf8(value)).ShouldBe(expected);
    }

    [Fact]
    public void An_int_is_written_exactly_as_the_double_of_the_same_value()
    {
        // Every int is exact in a double, so its digits are D-08's double output; this pins that by construction.
        var failures = new List<string>();
        var random = new SplitMix64(0x4E1B7C93A2D05F86UL);
        var samples = new List<int> { int.MinValue, int.MaxValue, 0, -1 };
        for (var i = 0; i < RandomCount; i++)
        {
            samples.Add(unchecked((int)random.NextUInt64()));
        }

        foreach (var value in samples)
        {
            var integer = JsonNumber.FormatInt64Utf8(value);
            JsonNumber.TryFormatDoubleUtf8(value, out var asDouble).ShouldBeTrue();
            if (!integer.SequenceEqual(asDouble))
            {
                Report(failures, $"{value.ToString(CultureInfo.InvariantCulture)}: int \"{Encoding.UTF8.GetString(integer)}\", double \"{Encoding.UTF8.GetString(asDouble)}\"");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Formatting_ignores_the_current_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            // A clone of the invariant culture needs no ICU data on any host.
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NegativeSign = ((char)0x2212).ToString();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = culture;

            Utf8Double(-1.5).ShouldBe("-1.5");
            Utf8Single(-16.6f).ShouldBe("-16.6");
            Encoding.UTF8.GetString(JsonNumber.FormatInt64Utf8(int.MinValue)).ShouldBe("-2147483648");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Doubles_round_trip_through_the_written_bytes()
    {
        var failures = new List<string>();
        var random = new SplitMix64(0x7D3A91C4E05B2F68UL);
        for (var i = 0; i < RandomCount; i++)
        {
            CheckDouble(random.NextUInt64(), failures);
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Floats_round_trip_through_the_written_bytes()
    {
        var failures = new List<string>();
        var random = new SplitMix64(0x2C6F04B9D81E7A35UL);
        for (var i = 0; i < RandomCount; i++)
        {
            CheckSingle(unchecked((uint)random.NextUInt64()), failures);
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Subnormal_doubles_round_trip_through_the_written_bytes()
    {
        var failures = new List<string>();
        var random = new SplitMix64(0xB85E2A07F3C91D64UL);
        for (var i = 0; i < SubnormalCount; i++)
        {
            var fraction = random.NextUInt64() & 0x000FFFFFFFFFFFFFUL;
            CheckDouble(fraction, failures);
            CheckDouble(0x8000000000000000UL | fraction, failures);
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Subnormal_floats_round_trip_through_the_written_bytes()
    {
        var failures = new List<string>();
        var random = new SplitMix64(0x19D4F6A3C0E87B52UL);
        for (var i = 0; i < SubnormalCount; i++)
        {
            var fraction = unchecked((uint)random.NextUInt64()) & 0x007FFFFFU;
            CheckSingle(fraction, failures);
            CheckSingle(0x80000000U | fraction, failures);
        }

        failures.ShouldBeEmpty();
    }

    // On every target the in-repo parser reads the bytes back and Utf8JsonReader checks them against the JSON number
    // grammar; on net10.0 the runtime's correctly rounded UTF-8 parser is a further, independent oracle.
    private static void CheckDouble(ulong bits, List<string> failures)
    {
        var value = NumberBits.ToDouble(bits);
        var finite = !double.IsNaN(value) && !double.IsInfinity(value);
        var written = JsonNumber.TryFormatDoubleUtf8(value, out var utf8);
        if (written != finite)
        {
            Report(failures, $"{NumberBits.Hex(bits)}: written {written}, finite {finite}");
            return;
        }

        if (!finite)
        {
            return;
        }

        var text = Encoding.UTF8.GetString(utf8!);
        var expected = value == 0 ? 0UL : bits;
        CheckGrammar(NumberBits.Hex(bits), utf8!, failures);
        if (!JsonNumber.TryParseDouble(utf8!, out var ours) || NumberBits.Of(ours) != expected)
        {
            Report(failures, $"{NumberBits.Hex(bits)} written as \"{text}\" read back as {NumberBits.Hex(NumberBits.Of(ours))}");
        }
#if NET
        if (!double.TryParse(utf8, NumberStyles.Float, CultureInfo.InvariantCulture, out var runtime) || NumberBits.Of(runtime) != expected)
        {
            Report(failures, $"{NumberBits.Hex(bits)} written as \"{text}\" runtime read {NumberBits.Hex(NumberBits.Of(runtime))}");
        }
#endif
    }

    private static void CheckSingle(uint bits, List<string> failures)
    {
        var value = NumberBits.ToSingle(bits);
        var finite = !float.IsNaN(value) && !float.IsInfinity(value);
        var written = JsonNumber.TryFormatSingleUtf8(value, out var utf8);
        if (written != finite)
        {
            Report(failures, $"{NumberBits.Hex(bits)}: written {written}, finite {finite}");
            return;
        }

        if (!finite)
        {
            return;
        }

        var text = Encoding.UTF8.GetString(utf8!);
        var expected = value == 0 ? 0U : bits;
        CheckGrammar(NumberBits.Hex(bits), utf8!, failures);
        if (!JsonNumber.TryParseSingle(utf8!, out var ours) || NumberBits.Of(ours) != expected)
        {
            Report(failures, $"{NumberBits.Hex(bits)} written as \"{text}\" read back as {NumberBits.Hex(NumberBits.Of(ours))}");
        }
#if NET
        if (!float.TryParse(utf8, NumberStyles.Float, CultureInfo.InvariantCulture, out var runtime) || NumberBits.Of(runtime) != expected)
        {
            Report(failures, $"{NumberBits.Hex(bits)} written as \"{text}\" runtime read {NumberBits.Hex(NumberBits.Of(runtime))}");
        }
#endif
    }

    private static void CheckGrammar(string input, byte[] utf8, List<string> failures)
    {
        var text = Encoding.UTF8.GetString(utf8);
        if (utf8.Any(b => b >= 0x80))
        {
            Report(failures, $"grammar: {input} written as \"{text}\" holds a non-ASCII byte");
            return;
        }

        try
        {
            var reader = new Utf8JsonReader(utf8);
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number || reader.BytesConsumed != utf8.Length || reader.Read())
            {
                Report(failures, $"grammar: {input} written as \"{text}\" is not one whole JSON number");
            }
        }
        catch (JsonException exception)
        {
            Report(failures, $"grammar: {input} written as \"{text}\" rejected by Utf8JsonReader: {exception.Message}");
        }
    }

    private static string Utf8Double(double value)
    {
        JsonNumber.TryFormatDoubleUtf8(value, out var utf8).ShouldBeTrue();
        return Encoding.UTF8.GetString(utf8!);
    }

    private static string Utf8Single(float value)
    {
        JsonNumber.TryFormatSingleUtf8(value, out var utf8).ShouldBeTrue();
        return Encoding.UTF8.GetString(utf8!);
    }

    private static void Report(List<string> failures, string message)
    {
        if (failures.Count < MaxReportedFailures)
        {
            failures.Add(message);
        }
    }
}

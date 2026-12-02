using System.Collections.Generic;
using System.Globalization;
using AmberIndex.Internal.Numbers;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// The parser against an independent oracle: net10.0's <c>double.Parse</c> and <c>float.Parse</c>, which are correctly
/// rounded for any number of digits. The parser reports a value beyond the finite range as false where the oracle gives
/// an infinity. .NET Framework's parsers are not correctly rounded, so there the golden tables are the check.
/// </summary>
public sealed class JsonNumberOracleTests
{
    // 1 + 2^-53 and 1 + 2^-24, the exact ties above 1 for a double and a float: digits past the 800 the parser keeps
    // must still break them.
    private const string DoubleTie = "1.00000000000000011102230246251565404236316680908203125";
    private const string SingleTie = "1.000000059604644775390625";

    private static readonly Dictionary<string, string> Lexemes = new()
    {
        ["19 digits"] = "1234567890123456789",
        ["20 digits"] = "12345678901234567890",
        ["21 digits"] = "123456789012345678901",
        ["10^19"] = "10000000000000000000",
        ["20 nines"] = "99999999999999999999",
        ["20 nines scaled"] = "-99999999999999999999e-1",
        ["small with 43 digits"] = "0.000000000000000000001234567890123456789012",
        ["800-digit double tie"] = Run(DoubleTie, 800),
        ["801-digit double tie"] = Run(DoubleTie, 801),
        ["100000-digit double tie"] = Run(DoubleTie, 100_000),
        ["800-digit float tie"] = Run(SingleTie, 800),
        ["801-digit float tie"] = Run(SingleTie, 801),
        ["100000-digit float tie"] = Run(SingleTie, 100_000),
        ["800 nines"] = "0." + new string('9', 800),
        ["801 nines"] = "0." + new string('9', 801),
        ["100000 nines"] = "0." + new string('9', 100_000),
        ["negative zero"] = "-0",
        ["overflow"] = "1e999",
        ["underflow"] = "1e-999",
        ["negative underflow"] = "-1e-999",
    };

    public static TheoryData<string> Names => new(Lexemes.Keys);

    [Theory]
    [MemberData(nameof(Names))]
    public void TryParseDouble_matches_the_runtime_oracle(string name)
    {
#if NET
        var lexeme = Lexemes[name];
        var parsed = JsonNumber.TryParseDouble(NumberBits.Utf8(lexeme), out var value);
        var oracle = double.Parse(lexeme, NumberStyles.Float, CultureInfo.InvariantCulture);

        if (double.IsInfinity(oracle))
        {
            parsed.ShouldBeFalse();
        }
        else
        {
            parsed.ShouldBeTrue();
            NumberBits.Hex(NumberBits.Of(value)).ShouldBe(NumberBits.Hex(NumberBits.Of(oracle)));
        }
#else
        Assert.Skip("The .NET Framework parser is not correctly rounded, so it is no oracle for '" + name + "'; the net10.0 run checks this.");
#endif
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TryParseSingle_matches_the_runtime_oracle(string name)
    {
#if NET
        var lexeme = Lexemes[name];
        var parsed = JsonNumber.TryParseSingle(NumberBits.Utf8(lexeme), out var value);
        var oracle = float.Parse(lexeme, NumberStyles.Float, CultureInfo.InvariantCulture);

        if (float.IsInfinity(oracle))
        {
            parsed.ShouldBeFalse();
        }
        else
        {
            parsed.ShouldBeTrue();
            NumberBits.Hex(NumberBits.Of(value)).ShouldBe(NumberBits.Hex(NumberBits.Of(oracle)));
        }
#else
        Assert.Skip("The .NET Framework parser is not correctly rounded, so it is no oracle for '" + name + "'; the net10.0 run checks this.");
#endif
    }

    // A tie's digits padded with zeros to digits significant digits, the last one a 1 that rounds it up.
    private static string Run(string tie, int digits) =>
        tie + new string('0', digits - (tie.Length - 1) - 1) + "1";
}

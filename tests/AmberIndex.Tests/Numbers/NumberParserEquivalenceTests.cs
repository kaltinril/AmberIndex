using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using AmberIndex.Internal.Numbers;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// Seeded differential tests (T14.3.1): the parser's 128-bit fast path must return exactly the bits of the
/// <see cref="BigInteger"/> path (<see cref="NumberParser.TryParseExact"/>, the oracle) on lexemes inside its window
/// (19 significant digits, decimal exponents -27 to 19) and across its edges, and on halfway points, where a
/// rounding slip shows.
/// </summary>
public sealed class NumberParserEquivalenceTests
{
    private const int RandomLexemeCount = 600_000;
    private const int HalfwayDrawCount = 60_000;
    private const int MaxReportedFailures = 10;

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_random_double_lexemes() =>
        AssertParsesMatch(RandomLexemes(new SplitMix64(0xFA57_0001UL)), BinaryFormat.Double);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_random_single_lexemes() =>
        AssertParsesMatch(RandomLexemes(new SplitMix64(0xFA57_0002UL)), BinaryFormat.Single);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_double_halfway_lexemes() =>
        AssertParsesMatch(HalfwayLexemes(new SplitMix64(0xFA57_0003UL), BinaryFormat.Double), BinaryFormat.Double);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_single_halfway_lexemes() =>
        AssertParsesMatch(HalfwayLexemes(new SplitMix64(0xFA57_0004UL), BinaryFormat.Single), BinaryFormat.Single);

    private static void AssertParsesMatch(IEnumerable<string> lexemes, BinaryFormat format)
    {
        var failures = new List<string>();
        foreach (var lexeme in lexemes)
        {
            var utf8 = NumberBits.Utf8(lexeme);
            var fastOk = NumberParser.TryParse(utf8, format, out var fast);
            var exactOk = NumberParser.TryParseExact(utf8, format, out var exact);
            if (fastOk != exactOk || fast != exact)
            {
                Report(failures, $"\"{lexeme}\": fast {(fastOk ? NumberBits.Hex(fast) : "out of range")}, exact {(exactOk ? NumberBits.Hex(exact) : "out of range")}");
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>
    /// Up to 20 significant digits (the fast path takes 19) at decimal exponents from -50 to 30 (it takes -27 to 19),
    /// written in every lexeme shape: exponent form, plain decimals, leading zeros, trailing zeros.
    /// </summary>
    private static IEnumerable<string> RandomLexemes(SplitMix64 random)
    {
        var builder = new StringBuilder();
        var digits = new StringBuilder();
        for (var i = 0; i < RandomLexemeCount; i++)
        {
            digits.Clear();
            var digitCount = 1 + random.Next(20);
            digits.Append((char)('1' + random.Next(9)));
            var zeroTail = random.Next(4) == 0 ? random.Next(digitCount) : 0;
            for (var d = 1; d < digitCount; d++)
            {
                digits.Append(d >= digitCount - zeroTail ? '0' : (char)('0' + random.Next(10)));
            }

            builder.Clear();
            if (random.Next(2) == 0)
            {
                builder.Append('-');
            }

            switch (random.Next(4))
            {
                case 0:
                    builder.Append(digits).Append(random.Next(2) == 0 ? 'e' : 'E').Append(Invariant(random.Next(81) - 50));
                    break;
                case 1:
                    var split = random.Next(digitCount + 1);
                    if (split == 0)
                    {
                        builder.Append('0');
                    }

                    builder.Append(digits.ToString(0, split));
                    if (split < digitCount)
                    {
                        builder.Append('.').Append(digits.ToString(split, digitCount - split));
                    }

                    break;
                case 2:
                    builder.Append("0.").Append('0', random.Next(31)).Append(digits);
                    break;
                default:
                    builder.Append(digits).Append('0', random.Next(26));
                    break;
            }

            yield return builder.ToString();
        }
    }

    /// <summary>
    /// The exact midpoint between two adjacent values of the format, written with at most 19 significant digits so
    /// the fast path takes it, and the four decimals one unit away from it at the same and the next digit position,
    /// so rounding half to even and the inexact (sticky) case are both checked.
    /// </summary>
    private static IEnumerable<string> HalfwayLexemes(SplitMix64 random, BinaryFormat format)
    {
        var isDouble = format == BinaryFormat.Double;
        for (var i = 0; i < HalfwayDrawCount; i++)
        {
            var significand = (random.NextUInt64() >> (64 - format.FractionBits)) | format.HiddenBit;

            // Midpoint = (2m + 1) * 2^binaryExponent; these ranges keep its significant digits at 19 or fewer.
            var binaryExponent = isDouble ? random.Next(14) - 4 : random.Next(56) - 16;
            var odd = (new BigInteger(significand) * 2) + 1;
            BigInteger numerator;
            var decimalExponent = 0;
            if (binaryExponent >= 0)
            {
                numerator = odd << binaryExponent;
            }
            else
            {
                numerator = odd * BigInteger.Pow(5, -binaryExponent);
                decimalExponent = binaryExponent;
            }

            var sign = random.Next(2) == 0 ? "-" : string.Empty;
            yield return sign + Lexeme(numerator, decimalExponent);
            yield return sign + Lexeme(numerator - 1, decimalExponent);
            yield return sign + Lexeme(numerator + 1, decimalExponent);
            yield return sign + Lexeme((numerator * 10) - 1, decimalExponent - 1);
            yield return sign + Lexeme((numerator * 10) + 1, decimalExponent - 1);
        }
    }

    private static string Lexeme(BigInteger numerator, int decimalExponent) =>
        numerator.ToString(CultureInfo.InvariantCulture) + "e" + Invariant(decimalExponent);

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Report(List<string> failures, string message)
    {
        if (failures.Count < MaxReportedFailures)
        {
            failures.Add(message);
        }
    }
}

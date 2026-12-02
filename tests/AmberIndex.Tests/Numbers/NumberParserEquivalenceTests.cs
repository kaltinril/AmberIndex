using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using AmberIndex.Internal.Numbers;
using AmberIndex.Tests.Support;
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
    // The normal counts; a long run (AMBERINDEX_MUTATION_ITERATIONS, read as the mutation tests read it) sets the random
    // lexemes per test, and the halfway draws follow at a fifth of them.
    private static readonly int RandomLexemeCount = MutationHarness.Cases(100_000);
    private static readonly int HalfwayDrawCount = RandomLexemeCount / 5;
    private const int MaxReportedFailures = 10;

    private static readonly BigInteger MaxFastSignificand = BigInteger.Pow(10, 19);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_random_double_lexemes() =>
        AssertParsesMatch(RandomLexemes(new SplitMix64(0xFA57_0001UL)), BinaryFormat.Double);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_random_single_lexemes() =>
        AssertParsesMatch(RandomLexemes(new SplitMix64(0xFA57_0002UL)), BinaryFormat.Single);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_double_halfway_lexemes() =>
        AssertParsesMatch(HalfwayLexemes(new SplitMix64(0xFA57_0003UL), BinaryFormat.Double), BinaryFormat.Double)
            .ShouldBeGreaterThan(HalfwayDrawCount * 3);

    [Fact]
    public void TryParse_fast_path_matches_the_exact_path_on_single_halfway_lexemes() =>
        AssertParsesMatch(HalfwayLexemes(new SplitMix64(0xFA57_0004UL), BinaryFormat.Single), BinaryFormat.Single)
            .ShouldBeGreaterThan(HalfwayDrawCount * 3);

    // Rounding up from all ones carries into the next binade: 2^53 - 1/2 and 2^24 - 1/2 are ties that go to the even
    // neighbour above, and 5119999847412109375e-16 is the float tie 512 - 2^-16, reached through the divisions by
    // 5^13 and 5^3. (2^54 - 1) * 10^9 rounds up through a long carry in a 128-bit product.
    [Theory]
    [InlineData("9007199254740991.5", true, 0x4340000000000000UL)]
    [InlineData("9007199254740991.75", true, 0x4340000000000000UL)]
    [InlineData("16777215.5", false, 0x4B800000UL)]
    [InlineData("16777215.75", false, 0x4B800000UL)]
    [InlineData("5119999847412109375e-16", false, 0x44000000UL)]
    [InlineData("18014398509481983e9", true, 0x452DCD6500000000UL)]
    public void TryParse_fast_path_carries_when_rounding_up(string lexeme, bool isDouble, ulong expectedBits)
    {
        var format = isDouble ? BinaryFormat.Double : BinaryFormat.Single;
        NumberParser.TryParse(NumberBits.Utf8(lexeme), format, out var fast).ShouldBeTrue();
        NumberParser.TryParseExact(NumberBits.Utf8(lexeme), format, out var exact).ShouldBeTrue();
        NumberBits.Hex(fast).ShouldBe(NumberBits.Hex(expectedBits));
        NumberBits.Hex(exact).ShouldBe(NumberBits.Hex(expectedBits));
    }

    // Just inside and just outside the window: 19 digits at decimal exponents -27 and 19 take the fast path; 10^-28,
    // a decimal exponent of 20 and 20 significant digits take the BigInteger path.
    [Theory]
    [InlineData("1e-27")]
    [InlineData("1e-28")]
    [InlineData("9999999999999999999e-27")]
    [InlineData("9999999999999999999e19")]
    [InlineData("9999999999999999999e20")]
    [InlineData("99999999999999999999e-1")]
    public void TryParse_fast_path_matches_the_exact_path_at_the_window_edges(string lexeme)
    {
        AssertParsesMatch(new[] { lexeme, "-" + lexeme }, BinaryFormat.Double);
        AssertParsesMatch(new[] { lexeme, "-" + lexeme }, BinaryFormat.Single);
    }

    private static int AssertParsesMatch(IEnumerable<string> lexemes, BinaryFormat format)
    {
        var failures = new List<string>();
        var count = 0;
        foreach (var lexeme in lexemes)
        {
            var utf8 = NumberBits.Utf8(lexeme);
            var fastOk = NumberParser.TryParse(utf8, format, out var fast);
            var exactOk = NumberParser.TryParseExact(utf8, format, out var exact);
            if (fastOk != exactOk || fast != exact)
            {
                Report(failures, $"\"{lexeme}\": fast {(fastOk ? NumberBits.Hex(fast) : "out of range")}, exact {(exactOk ? NumberBits.Hex(exact) : "out of range")}");
            }

            count++;
        }

        failures.ShouldBeEmpty();
        return count;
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
    /// Exact midpoints between two adjacent normal values of the format, (2m + 1) * 2^e, and the four decimals one unit
    /// away from each at the same and at the next digit position, so rounding half to even and the inexact (sticky)
    /// case are both checked. Half the draws use a small e (integers, or fractions with up to 3 decimal places for
    /// doubles and 16 for floats); the other half make 2m + 1 a multiple of 5^k and e at least k, so the midpoint
    /// q * 2^(e - k) * 10^k is written at a positive decimal exponent. Only lexemes the fast path takes (at most 19
    /// significant digits, decimal exponent -27 to 19) are kept; the caller checks that most survive.
    /// </summary>
    private static IEnumerable<string> HalfwayLexemes(SplitMix64 random, BinaryFormat format)
    {
        var precision = format.Precision;
        var isDouble = format == BinaryFormat.Double;

        // k stays below the window's largest decimal exponent (19) and keeps 5^k at most the largest odd 2m + 1
        // (5^10 < 2^25 for floats).
        var maxFivePower = isDouble ? 19 : 10;
        var lowestOdd = (BigInteger.One << precision) + 1;
        var highestOdd = (BigInteger.One << (precision + 1)) - 1;
        for (var i = 0; i < HalfwayDrawCount; i++)
        {
            BigInteger odd;
            int binaryExponent;
            if (i % 2 == 0)
            {
                var significand = (random.NextUInt64() >> (64 - format.FractionBits)) | format.HiddenBit;
                odd = (new BigInteger(significand) * 2) + 1;
                binaryExponent = isDouble ? random.Next(10) - 3 : random.Next(56) - 16;
            }
            else
            {
                var k = 1 + random.Next(maxFivePower);
                var five = BigInteger.Pow(5, k);
                var low = ((lowestOdd - 1) / five) + 1;
                var high = highestOdd / five;
                var q = low + new BigInteger(random.NextUInt64() % (ulong)(high - low + 1));
                if (q.IsEven)
                {
                    q += q < high ? 1 : -1;
                }

                odd = q * five;
                binaryExponent = k + random.Next(64 - precision + (2 * k));
            }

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
            var candidates = new[]
            {
                (numerator, decimalExponent),
                (numerator - 1, decimalExponent),
                (numerator + 1, decimalExponent),
                ((numerator * 10) - 1, decimalExponent - 1),
                ((numerator * 10) + 1, decimalExponent - 1),
            };
            foreach (var (candidate, exponent) in candidates)
            {
                if (TryFastPathLexeme(candidate, exponent, out var lexeme))
                {
                    yield return sign + lexeme;
                }
            }
        }
    }

    /// <summary>Writes numerator * 10^exponent without trailing zeros, if the fast path would take it.</summary>
    private static bool TryFastPathLexeme(BigInteger numerator, int exponent, out string lexeme)
    {
        while (!numerator.IsZero && (numerator % 10).IsZero)
        {
            numerator /= 10;
            exponent++;
        }

        lexeme = Lexeme(numerator, exponent);
        return numerator < MaxFastSignificand && exponent >= -27 && exponent <= 19;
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

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AmberIndex.Internal.Numbers;
using AmberIndex.Tests.Numbers;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="JsonNumber"/> (T13.3.1): every number lexeme in the fixtures and a set of synthetic edge
/// cases, mutated, must never make the parser or formatter throw, must give the same answer twice, must agree with the
/// <see cref="NumberParser.TryParseExact"/> big-integer path and with <see cref="Utf8JsonReader"/>'s number syntax, and
/// must round-trip through the formatter.
/// </summary>
public sealed class JsonNumberMutationTests
{
    private const int CasesPerSeed = 2000;

    private static readonly Regex Lexeme = new(@"^-?(?<int>0|[1-9][0-9]*)(\.(?<frac>[0-9]+))?([eE](?<exp>[+-]?[0-9]+))?\z", RegexOptions.CultureInvariant);

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_lexemes_never_throw_and_parse_the_same_twice(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, lexeme =>
        {
            var isDouble = JsonNumber.TryParseDouble(lexeme, out var first);
            JsonNumber.TryParseDouble(lexeme, out var second).ShouldBe(isDouble);
            Bits(second).ShouldBe(Bits(first));
            var isSingle = JsonNumber.TryParseSingle(lexeme, out var firstSingle);
            JsonNumber.TryParseSingle(lexeme, out var secondSingle).ShouldBe(isSingle);
            Bits(secondSingle).ShouldBe(Bits(firstSingle));
            if (!isDouble)
            {
                Bits(first).ShouldBe(0UL, "a failed parse gives +0");
            }

            return isDouble;
        });

        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 20),
            () => result.Rejected.ShouldBeGreaterThan(result.Cases / 4));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_lexemes_that_parse_agree_with_the_exact_path_and_the_reader(ulong seed)
    {
        var magnitudeClaims = 0;
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, lexeme =>
        {
            var isDouble = JsonNumber.TryParseDouble(lexeme, out var value);
            var isSingle = JsonNumber.TryParseSingle(lexeme, out var single);

            // The big-integer path is the fast path's oracle (D-08); a mutant must not split them.
            NumberParser.TryParseExact(lexeme, BinaryFormat.Double, out var exactBits).ShouldBe(isDouble, "TryParseExact (double)");
            if (isDouble)
            {
                Bits(value).ShouldBe(exactBits, "TryParseExact (double)");
            }

            NumberParser.TryParseExact(lexeme, BinaryFormat.Single, out var exactSingleBits).ShouldBe(isSingle, "TryParseExact (single)");
            if (isSingle)
            {
                Bits(single).ShouldBe(exactSingleBits, "TryParseExact (single)");
            }

            // A float's range is inside a double's, so a lexeme only a double can hold is fine, never the reverse.
            if (isSingle)
            {
                isDouble.ShouldBeTrue("TryParseSingle succeeded, so TryParseDouble must");
            }

            // Syntax: a lexeme parses only if System.Text.Json's reader reads exactly it as one number, and every such
            // lexeme parses unless its value is beyond the finite range.
            var isJsonNumber = IsWholeJsonNumber(lexeme);
            if (isDouble)
            {
                isJsonNumber.ShouldBeTrue("TryParseDouble accepted text the reader does not read as exactly one number");
            }
            else if (isJsonNumber)
            {
                isSingle.ShouldBeFalse("a double overflow is a float overflow");
                AssertOverflowsOnTheRuntime(lexeme);
            }

            // Magnitude, from exact big-integer exponent arithmetic: at 10^309 or more every lexeme overflows, and below
            // 10^-324 every one rounds to a signed zero. A route of its own on every target, net48 included.
            if (Magnitude(lexeme) is { } position && (position >= 310 || position <= -324))
            {
                magnitudeClaims++;
                if (position >= 310)
                {
                    isDouble.ShouldBeFalse($"the value is at least 10^{position - 1}");
                }
                else if (position <= -324)
                {
                    isDouble.ShouldBeTrue($"the value is below 10^{position}, a signed zero");
                    (value == 0).ShouldBeTrue($"the value is below 10^{position}, a signed zero");
                }
            }

            AssertMatchesTheRuntime(lexeme, isDouble, value, isSingle, single);
            return isDouble;
        });

        TestContext.Current.TestOutputHelper?.WriteLine($"magnitude route judged {magnitudeClaims} lexemes");
        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 20),
            () => magnitudeClaims.ShouldBeGreaterThan(result.Cases / 100, "lexemes the magnitude route judged"));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_lexemes_that_parse_round_trip_through_the_formatter(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, lexeme =>
        {
            if (JsonNumber.TryParseSingle(lexeme, out var single))
            {
                var text = JsonNumber.FormatSingle(single);
                JsonNumber.FormatSingle(single).ShouldBe(text, "FormatSingle twice");
                var utf8 = Encoding.UTF8.GetBytes(text);
                IsWholeJsonNumber(utf8).ShouldBeTrue($"FormatSingle wrote '{text}', not a JSON number");
                JsonNumber.TryParseSingle(utf8, out var back).ShouldBeTrue($"FormatSingle wrote '{text}'");

                // Negative zero is written "0" (documented), so it comes back as +0.
                Bits(back).ShouldBe(Bits(single == 0 ? 0f : single), $"'{text}'");
            }

            if (!JsonNumber.TryParseDouble(lexeme, out var value))
            {
                return false;
            }

            var formatted = JsonNumber.FormatDouble(value);
            JsonNumber.FormatDouble(value).ShouldBe(formatted, "FormatDouble twice");
            var bytes = Encoding.UTF8.GetBytes(formatted);
            IsWholeJsonNumber(bytes).ShouldBeTrue($"FormatDouble wrote '{formatted}', not a JSON number");
            JsonNumber.TryParseDouble(bytes, out var parsedBack).ShouldBeTrue($"FormatDouble wrote '{formatted}'");
            Bits(parsedBack).ShouldBe(Bits(value == 0 ? 0d : value), $"'{formatted}'");
            JsonNumber.FormatDouble(parsedBack).ShouldBe(formatted, "the formatted text is a fixed point");
            return true;
        });

        result.Accepted.ShouldBeGreaterThan(result.Cases / 20);
    }

    private static MutationCase<byte[]> Draw(Mutator mutator)
    {
        var source = mutator.Pick(MutationCorpus.NumberLexemes);
        var applied = new List<MutationKind>();

        // One case in sixteen is the seed itself, so every corpus lexeme is checked unmutated too.
        var lexeme = mutator.OneIn(16) ? (byte[])source.Clone() : mutator.Mutate(source, applied);
        return new MutationCase<byte[]>(lexeme, lexeme.Length, Encoding.UTF8.GetString(source), applied, MutationHarness.ShowBytes);
    }

    // True when the reader, with no leniency, reads the bytes as one number token spanning all of them.
    private static bool IsWholeJsonNumber(byte[] bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes);
            return reader.Read()
                && reader.TokenType == JsonTokenType.Number
                && reader.TokenStartIndex == 0
                && reader.ValueSpan.Length == bytes.Length
                && !reader.Read();
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // For an RFC 8259 lexeme with a non-zero digit, the p with value = 0.d1d2... * 10^p (d1 non-zero); otherwise null.
    private static BigInteger? Magnitude(byte[] lexeme)
    {
        var match = Lexeme.Match(Encoding.UTF8.GetString(lexeme));
        if (!match.Success)
        {
            return null;
        }

        var digits = match.Groups["int"].Value + match.Groups["frac"].Value;
        var firstNonZero = digits.TakeWhile(c => c == '0').Count();
        if (firstNonZero == digits.Length)
        {
            return null;
        }

        var exponent = match.Groups["exp"].Success ? BigInteger.Parse(match.Groups["exp"].Value, CultureInfo.InvariantCulture) : BigInteger.Zero;
        return match.Groups["int"].Value.Length - firstNonZero + exponent;
    }

    // net10.0's own parser is correctly rounded (IEEE 754-2008), so it is a third, independent route there. .NET
    // Framework's is not (D-08), so the net48 run relies on the exact path above.
    private static void AssertMatchesTheRuntime(byte[] lexeme, bool isDouble, double value, bool isSingle, float single)
    {
#if NET
        var text = Encoding.UTF8.GetString(lexeme);
        if (isDouble)
        {
            Bits(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)).ShouldBe(Bits(value), "double.Parse on net10.0");
        }

        if (isSingle)
        {
            Bits(float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)).ShouldBe(Bits(single), "float.Parse on net10.0");
        }
#else
        _ = (lexeme, isDouble, value, isSingle, single);
#endif
    }

    private static void AssertOverflowsOnTheRuntime(byte[] lexeme)
    {
#if NET
        double.IsInfinity(double.Parse(Encoding.UTF8.GetString(lexeme), NumberStyles.Float, CultureInfo.InvariantCulture))
            .ShouldBeTrue("TryParseDouble rejected a JSON number that net10.0 reads as finite");
#else
        _ = lexeme;
#endif
    }

    private static ulong Bits(double value) => NumberBits.Of(value);

    private static ulong Bits(float value) => NumberBits.Of(value);
}

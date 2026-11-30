using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AmberIndex.Internal.Numbers;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// Seeded property tests: formatting then parsing returns the same bits on every target. On net10.0 the runtime's
/// correctly rounded number code also serves as a comparison oracle, never as the source of an expectation.
/// </summary>
public sealed class JsonNumberRoundTripTests
{
    private const int RandomCount = 20000;
    private const int MaxReportedFailures = 10;

    [Fact]
    public void FormatDouble_then_TryParseDouble_returns_the_same_bits()
    {
        var failures = new List<string>();
        foreach (var value in SampleDoubles())
        {
            var text = JsonNumber.FormatDouble(value);
            var expected = value == 0 ? 0UL : NumberBits.Of(value);
            if (!JsonNumber.TryParseDouble(NumberBits.Utf8(text), out var parsed) || NumberBits.Of(parsed) != expected)
            {
                Report(failures, $"{NumberBits.Hex(NumberBits.Of(value))} formatted as \"{text}\" parsed as {NumberBits.Hex(NumberBits.Of(parsed))}");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void FormatSingle_then_TryParseSingle_returns_the_same_bits()
    {
        var failures = new List<string>();
        foreach (var value in SampleSingles())
        {
            var text = JsonNumber.FormatSingle(value);
            var expected = value == 0 ? 0U : NumberBits.Of(value);
            if (!JsonNumber.TryParseSingle(NumberBits.Utf8(text), out var parsed) || NumberBits.Of(parsed) != expected)
            {
                Report(failures, $"{NumberBits.Hex(NumberBits.Of(value))} formatted as \"{text}\" parsed as {NumberBits.Hex(NumberBits.Of(parsed))}");
            }
        }

        failures.ShouldBeEmpty();
    }

#if NET
    [Fact]
    public void FormatDouble_matches_the_runtime_round_trip_format_in_value_and_uses_no_more_digits()
    {
        // Lengths of whole strings are not comparable ("R" writes 1E+20 where the ECMAScript layout writes 21 digits),
        // so the oracle comparison is on significant digits and on the value both texts parse to (except zero,
        // where "R" keeps the sign and D-08 writes 0).
        var failures = new List<string>();
        foreach (var value in SampleDoubles())
        {
            var ours = JsonNumber.FormatDouble(value);
            var runtime = value.ToString("R", CultureInfo.InvariantCulture);
            var sameValue = value == 0
                || NumberBits.Of(double.Parse(ours, NumberStyles.Float, CultureInfo.InvariantCulture))
                    == NumberBits.Of(double.Parse(runtime, NumberStyles.Float, CultureInfo.InvariantCulture));
            if (!sameValue || SignificantDigits(ours).Length > SignificantDigits(runtime).Length)
            {
                Report(failures, $"{NumberBits.Hex(NumberBits.Of(value))}: \"{ours}\" versus \"{runtime}\"");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void FormatSingle_matches_the_runtime_round_trip_format_in_value_and_uses_no_more_digits()
    {
        var failures = new List<string>();
        foreach (var value in SampleSingles())
        {
            var ours = JsonNumber.FormatSingle(value);
            var runtime = value.ToString("R", CultureInfo.InvariantCulture);
            var sameValue = value == 0
                || NumberBits.Of(float.Parse(ours, NumberStyles.Float, CultureInfo.InvariantCulture))
                    == NumberBits.Of(float.Parse(runtime, NumberStyles.Float, CultureInfo.InvariantCulture));
            if (!sameValue || SignificantDigits(ours).Length > SignificantDigits(runtime).Length)
            {
                Report(failures, $"{NumberBits.Hex(NumberBits.Of(value))}: \"{ours}\" versus \"{runtime}\"");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void TryParseDouble_matches_the_runtime_parser_on_random_lexemes()
    {
        var failures = new List<string>();
        foreach (var lexeme in SampleLexemes(seed: 0x5EED0001UL))
        {
            var runtime = double.Parse(lexeme, NumberStyles.Float, CultureInfo.InvariantCulture);
            var ok = JsonNumber.TryParseDouble(NumberBits.Utf8(lexeme), out var ours);
            if (double.IsInfinity(runtime) ? ok : !ok || NumberBits.Of(ours) != NumberBits.Of(runtime))
            {
                Report(failures, $"\"{lexeme}\": ours {(ok ? NumberBits.Hex(NumberBits.Of(ours)) : "out of range")}, runtime {NumberBits.Hex(NumberBits.Of(runtime))}");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void TryParseSingle_matches_the_runtime_parser_on_random_lexemes()
    {
        var failures = new List<string>();
        foreach (var lexeme in SampleLexemes(seed: 0x5EED0002UL))
        {
            var runtime = float.Parse(lexeme, NumberStyles.Float, CultureInfo.InvariantCulture);
            var ok = JsonNumber.TryParseSingle(NumberBits.Utf8(lexeme), out var ours);
            if (float.IsInfinity(runtime) ? ok : !ok || NumberBits.Of(ours) != NumberBits.Of(runtime))
            {
                Report(failures, $"\"{lexeme}\": ours {(ok ? NumberBits.Hex(NumberBits.Of(ours)) : "out of range")}, runtime {NumberBits.Hex(NumberBits.Of(runtime))}");
            }
        }

        failures.ShouldBeEmpty();
    }

    private static string SignificantDigits(string text)
    {
        var mantissa = text.Split('e', 'E')[0];
        var digits = new StringBuilder();
        foreach (var c in mantissa)
        {
            if (c >= '0' && c <= '9')
            {
                digits.Append(c);
            }
        }

        return digits.ToString().Trim('0');
    }

    private static IEnumerable<string> SampleLexemes(ulong seed)
    {
        var random = new SplitMix64(seed);
        var builder = new StringBuilder();
        for (var i = 0; i < RandomCount; i++)
        {
            builder.Clear();
            if (random.Next(2) == 0)
            {
                builder.Append('-');
            }

            var digitCount = 1 + random.Next(i % 10 == 0 ? 60 : 20);
            builder.Append((char)('1' + random.Next(9)));
            for (var d = 1; d < digitCount; d++)
            {
                builder.Append((char)('0' + random.Next(10)));
            }

            builder.Append('e').Append((random.Next(700) - 360).ToString(CultureInfo.InvariantCulture));
            yield return builder.ToString();
        }
    }
#endif

    private static IEnumerable<double> SampleDoubles()
    {
        var random = new SplitMix64(0xA3B1E5D7C9F20468UL);
        for (var i = 0; i < RandomCount; i++)
        {
            var value = NumberBits.ToDouble(random.NextUInt64());
            if (!double.IsNaN(value) && !double.IsInfinity(value))
            {
                yield return value;
            }
        }

        for (var i = 0; i < 2000; i++)
        {
            yield return NumberBits.ToDouble(random.NextUInt64() & 0x800FFFFFFFFFFFFFUL);
        }

        for (var i = 0; i < 2000; i++)
        {
            yield return random.Next(1000000) / 1000.0;
        }

        // Powers of ten and their neighbours, around both layout switch points and the ends of the range.
        for (var exponent = -323; exponent <= 308; exponent++)
        {
            JsonNumber.TryParseDouble(NumberBits.Utf8("1e" + exponent.ToString(CultureInfo.InvariantCulture)), out var power).ShouldBeTrue();
            var bits = NumberBits.Of(power);
            yield return NumberBits.ToDouble(bits - 1);
            yield return power;
            yield return NumberBits.ToDouble(bits + 1);
        }

        // Every finite power of two: the normal ones are where the gap below is half the gap above.
        for (var exponent = 0; exponent < 1075 + 1023; exponent++)
        {
            yield return NumberBits.ToDouble(exponent < 52 ? 1UL << exponent : (ulong)(exponent - 51) << 52);
        }

        yield return double.MaxValue;
        yield return double.Epsilon;
        yield return -0.0;
    }

    private static IEnumerable<float> SampleSingles()
    {
        var random = new SplitMix64(0x0F1E2D3C4B5A6978UL);
        for (var i = 0; i < RandomCount; i++)
        {
            var value = NumberBits.ToSingle(unchecked((uint)random.NextUInt64()));
            if (!float.IsNaN(value) && !float.IsInfinity(value))
            {
                yield return value;
            }
        }

        for (var i = 0; i < 2000; i++)
        {
            yield return NumberBits.ToSingle(unchecked((uint)random.NextUInt64()) & 0x807FFFFFU);
        }

        for (var exponent = -45; exponent <= 38; exponent++)
        {
            JsonNumber.TryParseSingle(NumberBits.Utf8("1e" + exponent.ToString(CultureInfo.InvariantCulture)), out var power).ShouldBeTrue();
            var bits = NumberBits.Of(power);
            yield return NumberBits.ToSingle(bits - 1);
            yield return power;
            if (bits != 0x7F7FFFFFU)
            {
                yield return NumberBits.ToSingle(bits + 1);
            }
        }

        for (var exponent = 0; exponent < 150 + 127; exponent++)
        {
            yield return NumberBits.ToSingle(exponent < 23 ? 1U << exponent : (uint)(exponent - 22) << 23);
        }

        yield return float.MaxValue;
        yield return float.Epsilon;
        yield return -0f;
    }

    private static void Report(List<string> failures, string message)
    {
        if (failures.Count < MaxReportedFailures)
        {
            failures.Add(message);
        }
    }

    /// <summary>A fixed-algorithm generator, so every target sees the same sequence (System.Random gives no such promise).</summary>
    private sealed class SplitMix64
    {
        private ulong _state;

        public SplitMix64(ulong seed) => _state = seed;

        public ulong NextUInt64()
        {
            unchecked
            {
                var z = _state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public int Next(int exclusiveMax) => (int)(NextUInt64() % (ulong)exclusiveMax);
    }
}

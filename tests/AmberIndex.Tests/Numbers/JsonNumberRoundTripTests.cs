using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AmberIndex.Internal.Numbers;
using AmberIndex.Tests.Support;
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
    // The runtime's parser checks the value, and the shortest-form check trusts no runtime formatter ("R" on .NET 10.0.12
    // writes text that does not round-trip, such as for 2^-25): a text of n significant digits is shortest when neither
    // (n-1)-digit decimal around it parses to the value. Any shorter decimal in the value's rounding interval would put one
    // of those two in it too, since the interval is convex and holds the text.
    [Fact]
    public void FormatDouble_parses_back_with_the_runtime_parser_and_has_no_shorter_form()
    {
        var failures = new List<string>();
        foreach (var value in SampleDoubles())
        {
            var ours = JsonNumber.FormatDouble(value);
            var magnitude = NumberBits.Of(Math.Abs(value));
            var sameValue = value == 0 || NumberBits.Of(double.Parse(ours, NumberStyles.Float, CultureInfo.InvariantCulture)) == NumberBits.Of(value);
            var shorter = ShorterNeighbours(ours).Find(text => NumberBits.Of(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)) == magnitude);
            if (!sameValue || (value != 0 && shorter is not null))
            {
                Report(failures, $"{NumberBits.Hex(NumberBits.Of(value))}: \"{ours}\"{(shorter is null ? " parses to another value" : " has the shorter form " + shorter)}");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void FormatSingle_parses_back_with_the_runtime_parser_and_has_no_shorter_form()
    {
        var failures = new List<string>();
        foreach (var value in SampleSingles())
        {
            var ours = JsonNumber.FormatSingle(value);
            var magnitude = NumberBits.Of(Math.Abs(value));
            var sameValue = value == 0 || NumberBits.Of(float.Parse(ours, NumberStyles.Float, CultureInfo.InvariantCulture)) == NumberBits.Of(value);
            var shorter = ShorterNeighbours(ours).Find(text => NumberBits.Of(float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)) == magnitude);
            if (!sameValue || (value != 0 && shorter is not null))
            {
                Report(failures, $"{NumberBits.Hex(NumberBits.Of(value))}: \"{ours}\"{(shorter is null ? " parses to another value" : " has the shorter form " + shorter)}");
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

    // The positive decimals of one significant digit fewer just below and just above a number's text, as lexemes; none
    // for a one-digit text.
    private static List<string> ShorterNeighbours(string text)
    {
        var parts = text.TrimStart('-').Split('e', 'E');
        var exponent = parts.Length > 1 ? int.Parse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0;
        var mantissa = parts[0];
        var point = mantissa.IndexOf('.');
        var digits = point < 0 ? mantissa : mantissa.Remove(point, 1);
        if (point >= 0)
        {
            exponent -= mantissa.Length - point - 1;
        }

        var significant = digits.TrimEnd('0');
        exponent += digits.Length - significant.Length;
        significant = significant.TrimStart('0');
        if (significant.Length <= 1)
        {
            return [];
        }

        var below = significant.Substring(0, significant.Length - 1);
        var above = below.ToCharArray();
        var i = above.Length - 1;
        while (i >= 0 && above[i] == '9')
        {
            above[i--] = '0';
        }

        var aboveText = i < 0 ? "1" + new string(above) : IncrementAt(above, i);
        var scale = "e" + (exponent + 1).ToString(CultureInfo.InvariantCulture);
        return [below + scale, aboveText + scale];
    }

    private static string IncrementAt(char[] digits, int index)
    {
        digits[index]++;
        return new string(digits);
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
}

using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using AmberIndex.Internal.Numbers;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// Seeded differential tests (T14.3.1): the formatter's 128-bit path must write exactly what the
/// <see cref="BigInteger"/> path it mirrors writes (<see cref="ShortestFormatter.FormatExact"/>, the oracle), on
/// values across both edges of the range where 128 bits suffice, at powers of two and at short decimals.
/// </summary>
public sealed class ShortestFormatterEquivalenceTests
{
    private const int FormatCount = 300_000;
    private const int MaxReportedFailures = 10;

    [Fact]
    public void Format_fixed_width_path_matches_the_exact_path_on_doubles()
    {
        var random = new SplitMix64(0xFA57_0005UL);
        var failures = new List<string>();
        foreach (var bits in SampleDoubleBits(random))
        {
            var fast = ShortestFormatter.Format(bits, BinaryFormat.Double);
            var exact = ShortestFormatter.FormatExact(bits, BinaryFormat.Double);
            if (fast != exact)
            {
                Report(failures, $"{NumberBits.Hex(bits)}: fast \"{fast}\", exact \"{exact}\"");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Format_fixed_width_path_matches_the_exact_path_on_singles()
    {
        var random = new SplitMix64(0xFA57_0006UL);
        var failures = new List<string>();
        foreach (var bits in SampleSingleBits(random))
        {
            var fast = ShortestFormatter.Format(bits, BinaryFormat.Single);
            var exact = ShortestFormatter.FormatExact(bits, BinaryFormat.Single);
            if (fast != exact)
            {
                Report(failures, $"{NumberBits.Hex((uint)bits)}: fast \"{fast}\", exact \"{exact}\"");
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>
    /// Random significands at every binary exponent from -150 to 89, across both edges of the range where the 128-bit
    /// path fits (so its overflow checks run), every power of two there (where the gap below is half the gap above)
    /// with its neighbours, and the values of short decimals.
    /// </summary>
    private static IEnumerable<ulong> SampleDoubleBits(SplitMix64 random)
    {
        for (var i = 0; i < FormatCount; i++)
        {
            var biased = (ulong)(1023 + 52 + random.Next(240) - 150);
            yield return (random.NextUInt64() & 0x800F_FFFF_FFFF_FFFFUL) | (biased << 52);
        }

        for (var biased = 1023UL + 52 - 150; biased <= 1023 + 52 + 90; biased++)
        {
            var power = biased << 52;
            yield return power - 1;
            yield return power;
            yield return power + 1;
        }

        for (var i = 0; i < 20_000; i++)
        {
            JsonNumber.TryParseDouble(NumberBits.Utf8(Invariant(random.Next(1_000_000)) + "e" + Invariant(random.Next(20) - 10)), out var value).ShouldBeTrue();
            if (value != 0)
            {
                yield return NumberBits.Of(value);
            }
        }
    }

    /// <summary>Random finite floats over the whole range (it is narrow enough), every power of two with its neighbours.</summary>
    private static IEnumerable<ulong> SampleSingleBits(SplitMix64 random)
    {
        var produced = 0;
        while (produced < FormatCount)
        {
            var bits = (uint)random.NextUInt64();
            if (BinaryFormat.Single.IsFinite(bits))
            {
                produced++;
                yield return bits;
            }
        }

        for (var biased = 1U; biased < 255; biased++)
        {
            var power = biased << 23;
            yield return power - 1;
            yield return power;
            yield return power + 1;
        }
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Report(List<string> failures, string message)
    {
        if (failures.Count < MaxReportedFailures)
        {
            failures.Add(message);
        }
    }
}

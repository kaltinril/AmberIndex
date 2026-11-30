using System.Collections.Generic;
using System.Numerics;
using AmberIndex.Internal.Numbers;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Numbers;

/// <summary>
/// <see cref="Fixed128"/> against <see cref="BigInteger"/> on seeded operands of every bit length: each operation
/// is exact, and each one whose result needs more than 128 bits reports it instead of wrapping. The formatter's
/// equivalence with its <see cref="BigInteger"/> oracle rests on exactly this.
/// </summary>
public sealed class Fixed128Tests
{
    private const int RandomCount = 50_000;
    private const int MaxReportedFailures = 10;

    private static readonly BigInteger Limit = BigInteger.One << 128;

    [Fact]
    public void Multiply_returns_the_full_product()
    {
        var random = new SplitMix64(0xF128_0001UL);
        var failures = new List<string>();
        for (var i = 0; i < RandomCount; i++)
        {
            var left = Operand64(random);
            var right = Operand64(random);
            Check(failures, ToBig(Fixed128.Multiply(left, right)) == new BigInteger(left) * right, $"{left} * {right}");
        }

        Check(failures, ToBig(Fixed128.Multiply(ulong.MaxValue, ulong.MaxValue)) == new BigInteger(ulong.MaxValue) * ulong.MaxValue, "max * max");
        failures.ShouldBeEmpty();
    }

    [Fact]
    public void TryMultiply_is_exact_or_reports_overflow()
    {
        var random = new SplitMix64(0xF128_0002UL);
        var failures = new List<string>();
        for (var i = 0; i < RandomCount; i++)
        {
            var left = Operand128(random);
            var right = Operand64(random);
            var expected = ToBig(left) * right;
            var ok = Fixed128.TryMultiply(left, right, out var product);
            Check(failures, ok == (expected < Limit) && (!ok || ToBig(product) == expected), $"{ToBig(left)} * {right}");
        }

        // A carry out of the top word with a zero high product, and a non-zero high product.
        Check(failures, !Fixed128.TryMultiply(new Fixed128(ulong.MaxValue, ulong.MaxValue), 2, out _), "carry out of the top word");
        Check(failures, !Fixed128.TryMultiply(new Fixed128(1UL << 63, 0), 2, out _), "top bit shifted out");
        failures.ShouldBeEmpty();
    }

    [Fact]
    public void TryAdd_is_exact_or_reports_overflow()
    {
        var random = new SplitMix64(0xF128_0003UL);
        var failures = new List<string>();
        for (var i = 0; i < RandomCount; i++)
        {
            var left = Operand128(random);
            var right = Operand128(random);
            var expected = ToBig(left) + ToBig(right);
            var ok = Fixed128.TryAdd(left, right, out var sum);
            Check(failures, ok == (expected < Limit) && (!ok || ToBig(sum) == expected), $"{ToBig(left)} + {ToBig(right)}");
        }

        Check(failures, !Fixed128.TryAdd(new Fixed128(ulong.MaxValue, ulong.MaxValue), new Fixed128(0, 1), out _), "carry through both words");
        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Subtract_Compare_and_shifts_match_BigInteger()
    {
        var random = new SplitMix64(0xF128_0004UL);
        var failures = new List<string>();
        for (var i = 0; i < RandomCount; i++)
        {
            var a = Operand128(random);
            var b = Operand128(random);
            var big = ToBig(a);
            var other = ToBig(b);
            Check(failures, Fixed128.Compare(a, b) == big.CompareTo(other), $"compare {big} {other}");
            if (big >= other)
            {
                Check(failures, ToBig(Fixed128.Subtract(a, b)) == big - other, $"{big} - {other}");
            }

            var count = random.Next(130);
            var shifted = big << count;
            var ok = Fixed128.TryShiftLeft(a, count, out var left);
            Check(failures, ok == (shifted < Limit) && (!ok || ToBig(left) == shifted), $"{big} << {count}");

            var right = count % 128;
            Check(failures, ToBig(a.ShiftRight(right)) == big >> right, $"{big} >> {right}");
            Check(failures, a.LowBitsAreZero(count) == (big % (BigInteger.One << count)).IsZero, $"low {count} bits of {big}");
            Check(failures, a.BitLength == BinaryFormat.BitLength(big), $"bit length of {big}");
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void DivRem_returns_the_quotient_and_remainder()
    {
        var random = new SplitMix64(0xF128_0005UL);
        var failures = new List<string>();
        for (var i = 0; i < RandomCount; i++)
        {
            var dividend = Operand128(random);
            var divisor = (uint)(random.NextUInt64() >> random.Next(64));
            if (divisor == 0)
            {
                divisor = 1;
            }

            var expectedQuotient = BigInteger.DivRem(ToBig(dividend), divisor, out var expectedRemainder);
            var remainder = Fixed128.DivRem(dividend, divisor, out var quotient);
            Check(failures, ToBig(quotient) == expectedQuotient && remainder == expectedRemainder, $"{ToBig(dividend)} / {divisor}");
        }

        Check(failures, Fixed128.DivRem(new Fixed128(ulong.MaxValue, ulong.MaxValue), uint.MaxValue, out var q) == 0 && ToBig(q) == (Limit - 1) / uint.MaxValue, "max / max");
        failures.ShouldBeEmpty();
    }

    // Operands of every length from 0 to 64 (or 128) bits, so carries and overflow edges are both common.
    private static ulong Operand64(SplitMix64 random)
    {
        var length = random.Next(65);
        return length == 0 ? 0 : random.NextUInt64() >> (64 - length);
    }

    private static Fixed128 Operand128(SplitMix64 random)
    {
        var length = random.Next(129);
        if (length <= 64)
        {
            return new Fixed128(0, length == 0 ? 0 : random.NextUInt64() >> (64 - length));
        }

        return new Fixed128(random.NextUInt64() >> (128 - length), random.NextUInt64());
    }

    private static BigInteger ToBig(Fixed128 value) => (new BigInteger(value.High) << 64) | value.Low;

    private static void Check(List<string> failures, bool condition, string description)
    {
        if (!condition && failures.Count < MaxReportedFailures)
        {
            failures.Add(description);
        }
    }
}

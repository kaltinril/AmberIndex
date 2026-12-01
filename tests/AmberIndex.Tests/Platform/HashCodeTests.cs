#if !NET
using System;
using System.Collections.Generic;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Platform;

/// <summary>
/// HashCode on the netstandard2.0 core is its internal T01.4.4 polyfill, seen here through InternalsVisibleTo on the
/// net48 host; on net10.0 it is the BCL type, which needs no test, so this file compiles for the net48 host only. Hash
/// values are randomized per process, so these tests assert only the properties code may rely on, never a value.
/// </summary>
public sealed class HashCodeTests
{
    [Fact]
    public void Combine_is_stable_for_equal_inputs_within_a_process()
    {
        HashCode.Combine("Boss", 3, 1.5).ShouldBe(HashCode.Combine("Boss", 3, 1.5));
    }

    [Fact]
    public void Combine_equals_adding_the_same_values_in_order()
    {
        // Covers every queue position: 1 to 3 values stay queued, 4 run a full round, 5 to 8 mix both.
        for (var count = 1; count <= 8; count++)
        {
            var hash = new HashCode();
            for (var i = 0; i < count; i++)
            {
                hash.Add(i * 7919);
            }

            hash.ToHashCode().ShouldBe(CombineFirst(count), $"count {count}");
        }
    }

    [Fact]
    public void Combine_depends_on_order()
    {
        var forward = new HashSet<int>();
        var differ = 0;
        for (var i = 0; i < 1000; i++)
        {
            if (HashCode.Combine(i, i + 1) != HashCode.Combine(i + 1, i))
            {
                differ++;
            }

            forward.Add(HashCode.Combine(i, i + 1));
        }

        // A 32-bit hash may collide by chance; a broken mixer collides on nearly every input.
        differ.ShouldBeGreaterThan(990);
        forward.Count.ShouldBeGreaterThan(990);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Hash_depends_on_the_value_at_every_position(int position)
    {
        // Eight values fill two full rounds; varying one position must change the hash.
        var hashes = new HashSet<int>();
        for (var value = 0; value < 1000; value++)
        {
            var hash = new HashCode();
            for (var i = 1; i <= 8; i++)
            {
                hash.Add(i == position ? value : -i);
            }

            hashes.Add(hash.ToHashCode());
        }

        hashes.Count.ShouldBeGreaterThan(990);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Hash_depends_on_a_queued_value_that_never_completes_a_round(int count)
    {
        // With 1 to 3 (or 5 to 7) values the last ones stay queued and are mixed only by ToHashCode.
        var hashes = new HashSet<int>();
        for (var value = 0; value < 1000; value++)
        {
            var hash = new HashCode();
            for (var i = 1; i < count; i++)
            {
                hash.Add(-i);
            }

            hash.Add(value);
            hashes.Add(hash.ToHashCode());
        }

        hashes.Count.ShouldBeGreaterThan(990);
    }

    [Fact]
    public void Add_treats_null_as_zero_and_uses_the_comparer()
    {
        var withNull = new HashCode();
        withNull.Add<string?>(null);
        var withZero = new HashCode();
        withZero.Add(0);
        withNull.ToHashCode().ShouldBe(withZero.ToHashCode());

        var ignoreCase = new HashCode();
        ignoreCase.Add("TOKEN", StringComparer.OrdinalIgnoreCase);
        var lower = new HashCode();
        lower.Add("token", StringComparer.OrdinalIgnoreCase);
        ignoreCase.ToHashCode().ShouldBe(lower.ToHashCode());
    }

    private static int CombineFirst(int count) => count switch
    {
        1 => HashCode.Combine(0),
        2 => HashCode.Combine(0, 7919),
        3 => HashCode.Combine(0, 7919, 15838),
        4 => HashCode.Combine(0, 7919, 15838, 23757),
        5 => HashCode.Combine(0, 7919, 15838, 23757, 31676),
        6 => HashCode.Combine(0, 7919, 15838, 23757, 31676, 39595),
        7 => HashCode.Combine(0, 7919, 15838, 23757, 31676, 39595, 47514),
        _ => HashCode.Combine(0, 7919, 15838, 23757, 31676, 39595, 47514, 55433),
    };
}
#endif

using System;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The name tables a token set merges and looks up through (QA on PR #39, S1): names chosen so an unseeded hash puts them
/// all in one bucket must still cost constant work per name. Counted (entries in each name's bucket), not timed.
/// </summary>
public sealed class NameTableCollisionTests
{
    private const int Count = 4096;

    // 'a' (U+0061) and U+8061 differ only in bit 15, and FNV-1a's multiply never moves a difference to lower bits, so with
    // an unseeded FNV-1a every name of these two characters has the same low 15 bits, the bits that pick a bucket.
    [Fact]
    public void Names_that_collide_in_an_unseeded_hash_cost_constant_work_per_name()
    {
        var table = new NameTable<string>();
        var names = new string[Count];
        for (var i = 0; i < Count; i++)
        {
            var chars = new char[12];
            for (var bit = 0; bit < chars.Length; bit++)
            {
                chars[bit] = ((i >> bit) & 1) == 0 ? 'a' : '聡';
            }

            names[i] = new string(chars);
            table.Set(names[i], names[i]);
        }

        long walked = 0;
        foreach (var name in names)
        {
            table.Find(name.AsSpan()).ShouldBeSameAs(name);
            walked += table.ChainLength(name);
        }

        table.Count.ShouldBe(Count);
        walked.ShouldBeLessThan(8L * Count, $"{walked} entries in the buckets of {Count} names");
    }
}

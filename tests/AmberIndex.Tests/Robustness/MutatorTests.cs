using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The mutation engine itself: deterministic per seed on every target (so a failing case replays anywhere), never
/// modifies its source, keeps to its length cap, and every mutation kind both occurs and changes its input.
/// </summary>
public sealed class MutatorTests
{
    private const string Sample = "{\"color\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0.5, 0]}}, \"size\": {\"$value\": \"{a.b}\"}}";

    [Fact]
    public void The_same_seed_gives_the_same_mutants()
    {
        var source = Encoding.UTF8.GetBytes(Sample);

        var first = Mutants(new Mutator(0x5EED), source, 500);
        var second = Mutants(new Mutator(0x5EED), source, 500);

        second.ShouldBe(first);
    }

    [Fact]
    public void Different_seeds_give_different_mutants()
    {
        var source = Encoding.UTF8.GetBytes(Sample);

        var first = Mutants(new Mutator(1), source, 200);
        var second = Mutants(new Mutator(2), source, 200);

        first.Zip(second, (a, b) => a == b).Count(same => same).ShouldBeLessThan(20);
    }

    // A pinned digest of mutants: equal on net10.0 and net48, so a seed printed by a failing run on one target replays on
    // the other. The inputs are fixed here, not drawn from the corpus, so adding a fixture does not move it. Changing the
    // engine does; re-pin it only for a deliberate engine change, knowing that seeds recorded before it no longer replay.
    [Fact]
    public void Mutants_are_identical_on_every_target()
    {
        var digest = 14695981039346656037UL;
        var mutator = new Mutator(0xD16E57);
        var applied = new List<MutationKind>();
        var bytes = Encoding.UTF8.GetBytes(Sample);
        for (var i = 0; i < 300; i++)
        {
            digest = Fnv(digest, mutator.Mutate(bytes, applied));
            digest = Fnv(digest, Encoding.Unicode.GetBytes(mutator.Mutate("#/color/accent/$value", applied)));
        }

        digest.ShouldBe(6951777425776780449UL);
    }

    [Fact]
    public void Mutation_never_modifies_the_source()
    {
        var source = Encoding.UTF8.GetBytes(Sample);
        var copy = (byte[])source.Clone();
        var mutator = new Mutator(7);

        for (var i = 0; i < 2000; i++)
        {
            mutator.Mutate(source, []);
        }

        source.ShouldBe(copy);
    }

    [Fact]
    public void Mutants_never_exceed_the_length_cap()
    {
        var source = Encoding.UTF8.GetBytes(new string('[', Mutator.MaxLength - 10));
        var mutator = new Mutator(11);

        var longest = Enumerable.Range(0, 300).Max(_ => mutator.Mutate(source, []).Length);

        longest.ShouldBeLessThanOrEqualTo(Mutator.MaxLength);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_kind_changes_bytes_and_text(string kindName)
    {
        var kind = (MutationKind)Enum.Parse(typeof(MutationKind), kindName);
        var bytes = Encoding.UTF8.GetBytes(Sample);
        var mutator = new Mutator((ulong)kind + 1);

        var changedBytes = Enumerable.Range(0, 50).Count(_ => !mutator.MutateOnce(bytes, kind).SequenceEqual(bytes));
        var changedText = Enumerable.Range(0, 50).Count(_ => mutator.MutateOnce(Sample, kind) != Sample);

        new[] { changedBytes, changedText }.ShouldAllBe(changed => changed >= 40);
    }

    [Fact]
    public void Every_kind_is_drawn()
    {
        var source = Encoding.UTF8.GetBytes(Sample);
        var mutator = new Mutator(3);
        var drawn = new HashSet<MutationKind>();
        var applied = new List<MutationKind>();

        for (var i = 0; i < 1000; i++)
        {
            mutator.Mutate(source, applied);
            drawn.UnionWith(applied);
        }

        drawn.OrderBy(kind => kind).ShouldBe(Enum.GetValues(typeof(MutationKind)).Cast<MutationKind>());
    }

    [Fact]
    public void Invalid_encoding_inserts_bytes_that_are_not_UTF8()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        var mutator = new Mutator(5);

        var invalid = Enumerable.Range(0, 100).Count(_ =>
        {
            try
            {
                strict.GetString(mutator.MutateOnce(Encoding.UTF8.GetBytes(Sample), MutationKind.InvalidEncoding));
                return false;
            }
            catch (DecoderFallbackException)
            {
                return true;
            }
        });

        invalid.ShouldBe(100);
    }

    // Names, since MutationKind is internal and theory parameters of public tests must be public types.
    public static TheoryData<string> Kinds()
    {
        var data = new TheoryData<string>();
        foreach (var name in Enum.GetNames(typeof(MutationKind)))
        {
            data.Add(name);
        }

        return data;
    }

    private static List<string> Mutants(Mutator mutator, byte[] source, int count)
    {
        var mutants = new List<string>();
        var applied = new List<MutationKind>();
        for (var i = 0; i < count; i++)
        {
            mutants.Add(Convert.ToBase64String(mutator.Mutate(source, applied)) + " " + string.Join(",", applied));
        }

        return mutants;
    }

    private static ulong Fnv(ulong hash, byte[] bytes)
    {
        foreach (var b in bytes)
        {
            hash = unchecked((hash ^ b) * 1099511628211UL);
        }

        return unchecked((hash ^ 0xFF) * 1099511628211UL);
    }
}

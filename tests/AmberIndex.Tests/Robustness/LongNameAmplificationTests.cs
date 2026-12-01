using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using AmberIndex.Resolving;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// A long name must not be copied once per token under it or per token that names it (QA S1 and the path class): a
/// group with a long name and many children loads and resolves with work linear in the file, and the tokens depending on
/// a broken token with a long name share one message. Counted, not timed.
/// </summary>
public sealed class LongNameAmplificationTests
{
    private const int NameLength = 10_000;
    private const int Count = 5_000;

    private static readonly string LongName = new('n', NameLength);

    [Fact]
    public void Loading_many_children_of_a_long_named_group_allocates_linearly()
    {
        var input = Encoding.UTF8.GetBytes(LongGroup());
        TokenDocument.Load(input);

#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        TokenDocument.Load(input).Errors.ShouldBeEmpty();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan(Budget(input.Length), $"{allocated} bytes for {input.Length} bytes of input");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    [Fact]
    public void Resolving_many_children_of_a_long_named_group_allocates_linearly()
    {
        var input = Encoding.UTF8.GetBytes(LongGroup());
        TokenResolver.Resolve(TokenDocument.Load(input));

        // A fresh document: paths a node has built are kept, so a second resolve of the same one would hide the cost.
        var document = TokenDocument.Load(input);
#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        var resolved = TokenResolver.Resolve(document);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        resolved.Errors.ShouldBeEmpty();
        resolved.Tokens.Count.ShouldBe(Count + 1);
        resolved.Tokens[Count].ValueToken.ShouldBeSameAs(resolved.Tokens[0]);
        allocated.ShouldBeLessThan(Budget(input.Length), $"{allocated} bytes for {input.Length} bytes of input");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    // T02.8.3: a token set merges and looks up by name, one group at a time, so two layers over a long-named group with many
    // children, and their listing, cost work linear in the files; no path is built until it is read.
    [Fact]
    public void A_token_set_over_a_long_named_group_allocates_linearly()
    {
        var input = Encoding.UTF8.GetBytes(LongGroup());
        var overlay = new StringBuilder("{\"").Append(LongName).Append("\": {");
        for (var i = 0; i < Count; i += 2)
        {
            overlay.Append(i == 0 ? string.Empty : ", ").Append("\"c").Append(i).Append("\": {\"$value\": 2}");
        }

        var over = Encoding.UTF8.GetBytes(overlay.Append("}}").ToString());
        Layered(input, over).GetTokens().Count.ShouldBe(Count + 2);

        // Fresh documents: paths a node has built are kept.
        var first = TokenDocument.Load(input);
        var second = TokenDocument.Load(over);
#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        var set = new TokenSet();
        set.AddLayer(first);
        set.AddLayer(second);
        var listed = set.GetTokens().Count;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        set.Errors.ShouldBeEmpty();
        listed.ShouldBe(Count + 2);
        set.GetDouble(LongName + ".c0").ShouldBe(2);
        set.GetDouble(LongName + ".c1").ShouldBe(1);
        set.GetDouble("alias").ShouldBe(2);
        allocated.ShouldBeLessThan(Budget((2 * input.Length) + over.Length), $"{allocated} bytes for {input.Length} + {over.Length} bytes of input");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    // T13.2.4 (paths built on demand, accepted by default 2026-11-30): many findings under a long-named group, at load
    // (an unknown property each) and at resolution (a value of the wrong type each), cost what they cost under a short
    // name; each finding's path is built only when read, so the name is not copied once per finding.
    [Fact]
    public void Many_findings_under_a_long_named_group_cost_what_they_cost_under_a_short_one()
    {
        var longInput = Findings(LongName);
        var shortInput = Findings("n");
        Layered(longInput).Errors.Count.ShouldBe(2 * Count);
#if NET
        var longCost = Allocation.Least(() => LoadAndResolve(longInput), attempts: 1);
        var shortCost = Allocation.Least(() => LoadAndResolve(shortInput), attempts: 1);

        // The long file is NameLength bytes longer, read and kept a few times; a path per finding would add Count times it.
        (longCost - shortCost).ShouldBeLessThan(64L * NameLength, $"{longCost} bytes under the long name, {shortCost} under a short one");
        var errors = Layered(longInput).Errors;
        errors.Count(e => e.Kind == TokenErrorKind.TypeMismatch).ShouldBe(Count);
        errors[0].Path.ShouldBe(LongName + ".c0");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    private static void LoadAndResolve(byte[] input)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(input));
        set.Errors.Count.ShouldBe(2 * Count);
    }

    private static byte[] Findings(string groupName)
    {
        var json = new StringBuilder("{\"").Append(groupName).Append("\": {\"$type\": \"number\"");
        for (var i = 0; i < Count; i++)
        {
            json.Append(", \"c").Append(i).Append("\": {\"$value\": \"x\", \"$foo\": 1}");
        }

        return Encoding.UTF8.GetBytes(json.Append("}}").ToString());
    }

    // QA S1: every dependent names the broken token, so they share one message; each error's own path says which it is.
    [Fact]
    public void Dependents_of_a_broken_token_with_a_long_name_share_one_message()
    {
        var json = new StringBuilder("{\"").Append(LongName).Append("\": {\"$value\": 1}");
        for (var i = 0; i < Count; i++)
        {
            json.Append(", \"t").Append(i).Append("\": {\"$value\": \"{").Append(i + 1 < Count ? "t" + (i + 1) : LongName).Append("}\"}");
        }

        var text = json.Append('}').ToString();

        var resolved = TokenResolver.Resolve(TokenDocument.Load(text, new TokenLoadOptions { MaxAliasChainLength = Count + 1 }));

        resolved.Errors.Count.ShouldBe(Count + 1);
        resolved.Errors.Count(e => e.Kind == TokenErrorKind.DependsOnBrokenToken).ShouldBe(Count);
        RetainedMessageCharacters(resolved.Errors).ShouldBeLessThan(4L * text.Length);
    }

    // QA S2: a cycle's message names at most its first ten tokens, so a cycle of long names stays linear too.
    [Fact]
    public void A_cycle_of_long_names_has_one_short_message()
    {
        var json = new StringBuilder("{");
        for (var i = 0; i < 100; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append('"').Append(LongName).Append(i).Append("\": {\"$value\": \"{")
                .Append(LongName).Append((i + 1) % 100).Append("}\"}");
        }

        var text = json.Append('}').ToString();

        var resolved = TokenResolver.Resolve(TokenDocument.Load(text));

        resolved.Errors.Count.ShouldBe(100);
        RetainedMessageCharacters(resolved.Errors).ShouldBeLessThan(12L * (NameLength + 10));
    }

    // QA S1: each inherited copy of a token under a long-named group has its own path, built when a finding names it. The
    // characters of the paths findings build are limited in proportion to the file, so 25,600 untyped copies under a
    // 100,000-character name stop at ExtendsTooLarge instead of building 2.5 billion characters of paths.
    [Theory]
    [InlineData(10_000, 200)]
    [InlineData(100_000, 400)]
    public void Inherited_copies_under_a_long_named_group_stay_within_the_path_limit(int nameLength, int groups)
    {
        var json = new StringBuilder("{\"base\": {");
        for (var i = 0; i < 64; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"t").Append(i).Append("\": {\"$value\": 1}");
        }

        json.Append("}, \"").Append(new string('n', nameLength)).Append("\": {");
        for (var i = 0; i < groups; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"g").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var input = Encoding.UTF8.GetBytes(json.Append("}}").ToString());
        TokenResolver.Resolve(TokenDocument.Load(input));
        var document = TokenDocument.Load(input);

#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        var resolved = TokenResolver.Resolve(document);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan((64L * input.Length) + (32L << 20), $"{allocated} bytes for {input.Length} bytes of input");
#else
        var resolved = TokenResolver.Resolve(document);
#endif
        resolved.Errors.Count(e => e.Kind == TokenErrorKind.ExtendsTooLarge).ShouldBe(1);
        RetainedMessageCharacters(resolved.Errors).ShouldBeLessThan(4L * input.Length);
    }

    // Past the path limit, a written token depending on an inherited copy still says where the problem is written: at the
    // copy's defining token.
    [Fact]
    public void Past_the_path_limit_a_dependent_names_the_defining_token_of_an_inherited_copy()
    {
        var json = new StringBuilder("{\"base\": {\"t0\": {\"$value\": 1}}, \"").Append(LongName).Append("\": {");
        for (var i = 0; i < 2000; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"g").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        json.Append("}, \"w\": {\"$type\": \"number\", \"$value\": \"{").Append(LongName).Append(".g1999.t0}\"}}");

        var resolved = TokenResolver.Resolve(TokenDocument.Load(json.ToString()));

        resolved.Errors.Count(e => e.Kind == TokenErrorKind.ExtendsTooLarge).ShouldBe(1);
        resolved.Errors.Single(e => e.Path == "w").Message.ShouldContain("an inherited copy of 'base.t0'", Case.Sensitive);
    }

    private static string LongGroup()
    {
        var json = new StringBuilder("{\"").Append(LongName).Append("\": {\"$type\": \"number\"");
        for (var i = 0; i < Count; i++)
        {
            json.Append(", \"c").Append(i).Append("\": {\"$value\": 1}");
        }

        return json.Append("}, \"alias\": {\"$value\": \"{").Append(LongName).Append(".c0}\"}}").ToString();
    }

    private static TokenSet Layered(params byte[][] layers)
    {
        var set = new TokenSet();
        foreach (var layer in layers)
        {
            set.AddLayer(TokenDocument.Load(layer));
        }

        return set;
    }

    // The input, a copy of it and a fixed allowance; an amplified path costs the name length per child, 20 MB and more.
    private static long Budget(int inputLength) => (32L * inputLength) + (1L << 20);

    // Characters held by distinct message strings: a message shared by many errors counts once.
    private static long RetainedMessageCharacters(IEnumerable<TokenError> errors)
    {
        var seen = new HashSet<string>(ReferenceComparer.Instance);
        return errors.Where(e => seen.Add(e.Message)).Sum(e => (long)e.Message.Length);
    }

    private sealed class ReferenceComparer : IEqualityComparer<string>
    {
        public static readonly ReferenceComparer Instance = new();

        public bool Equals(string? x, string? y) => ReferenceEquals(x, y);

        public int GetHashCode(string obj) => RuntimeHelpers.GetHashCode(obj);
    }
}

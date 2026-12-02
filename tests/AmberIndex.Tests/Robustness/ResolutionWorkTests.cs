using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using AmberIndex.Resolving;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// T13.2.1: resolution work grows linearly with the file for every shape of reference graph: alias and pointer chains,
/// many aliases into one chain, a long cycle, a diamond of pointers whose naive walk doubles at every level, and
/// <c>$extends</c> fan-out and chains, whose inherited tokens are the output. Each shape is resolved at two sizes and the
/// larger may cost at most a little over twice the smaller, counted in bytes allocated on net10.0 (a count, not wall
/// time); on every target the shapes resolve to what they should under a guard that stops a hang. A walk recursive in a
/// chain is caught by the deeper stack tests in <c>Resolution</c>; the sizes here are for counting work.
/// </summary>
public sealed class ResolutionWorkTests
{
    private const int GuardSeconds = Guard.HangSeconds;

    public static TheoryData<string> Shapes { get; } = new(
        "alias chain", "pointer chain", "aliases into one chain", "cycle", "pointer diamond", "extends fan-out", "extends chain",
        "extends chain past the limit");

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Resolution_work_grows_linearly(string shape)
    {
        var (small, large) = (Build(shape, 1), Build(shape, 2));

        var (smallCost, smallResolved) = Cost(small);
        var (largeCost, largeResolved) = Cost(large);

        Expect(shape, smallResolved, 1);
        Expect(shape, largeResolved, 2);
#if NET
        // The work may grow with the output, the tokens resolved, where inheriting makes it outgrow the input; the $extends
        // limit keeps the output linear in the file.
        var growth = Math.Max((double)large.Length / small.Length, (double)largeResolved.Tokens.Count / smallResolved.Tokens.Count);
        TestContext.Current.TestOutputHelper?.WriteLine($"{shape}: {smallCost} bytes for {small.Length} characters and {smallResolved.Tokens.Count} tokens, then {largeCost} bytes at {growth:0.0} times the size");
        largeCost.ShouldBeLessThanOrEqualTo((long)(smallCost * growth * 1.25) + (1L << 20), $"{shape}: {smallCost} bytes, then {largeCost} with the input or output {growth:0.0} times larger");
        largeCost.ShouldBeLessThan((512L * large.Length) + (1024L * largeResolved.Tokens.Count) + (8L << 20), $"{shape}: {largeCost} bytes for {large.Length} characters and {largeResolved.Tokens.Count} tokens");
#endif
    }

    // A walk that took stack space per link would overflow a 256 KB thread long before 100,000 links. The default
    // MaxAliasChainLength stops the chain at its first token past the limit, and every token after it depends on that one.
    [Fact]
    public void A_100000_link_alias_chain_resolves_on_a_small_stack()
    {
        const int Links = 100_000;
        var json = new StringBuilder("{\"$type\": \"number\"");
        Chain(json, Links + 1, i => $"\"{{t{i - 1}}}\"");
        var text = json.Append('}').ToString();

        var unlimited = OnSmallStack(() => TokenResolver.Resolve(TokenDocument.Load(text, new TokenLoadOptions { MaxAliasChainLength = int.MaxValue })));
        var limited = OnSmallStack(() => TokenResolver.Resolve(TokenDocument.Load(text)));

        unlimited.Errors.ShouldBeEmpty();
        unlimited.TryGet("t" + N(Links), out var end).ShouldBeTrue();
        end.Value!.Value.GetRawText().ShouldBe("1");
        var limit = new TokenLoadOptions().MaxAliasChainLength;
        limited.Errors.Where(e => e.Kind == TokenErrorKind.AliasChainTooLong).Select(e => e.Path).ShouldBe(new string?[] { "t" + N(limit + 1) });
        limited.Errors.Count(e => e.Kind == TokenErrorKind.DependsOnBrokenToken).ShouldBe(Links - limit - 1);
        limited.Errors.Count.ShouldBe(Links - limit);
    }

    [Fact]
    public void A_100000_link_alias_cycle_is_circular_on_a_small_stack()
    {
        const int Links = 100_000;
        var json = new StringBuilder("{\"$type\": \"number\"");
        for (var i = 0; i < Links; i++)
        {
            json.Append(", \"t").Append(N(i)).Append("\": {\"$value\": \"{t").Append(N((i + 1) % Links)).Append("}\"}");
        }

        var text = json.Append('}').ToString();

        var resolved = OnSmallStack(() => TokenResolver.Resolve(TokenDocument.Load(text)));

        resolved.Errors.Count.ShouldBe(Links);
        resolved.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.CircularAlias);
    }

    // Runs work on a thread with a 256 KB stack and returns its result, or rethrows what it threw.
    private static T OnSmallStack<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = work();
                }
                catch (Exception e)
                {
                    failure = e;
                }
            },
            maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
        return result;
    }

    private static (long Bytes, ResolvedTokens Resolved) Cost(string text) =>
        Guard.Within(GuardSeconds, () =>
        {
            // The chains are far past the default MaxAliasChainLength; this test is about the work, not that limit.
            var document = TokenDocument.Load(text, new TokenLoadOptions { MaxAliasChainLength = int.MaxValue });
            var resolved = TokenResolver.Resolve(document);
#if NET
            return (Allocation.Least(() => TokenResolver.Resolve(document)), resolved);
#else
            return (0L, resolved);
#endif
        });

    // Each shape at scale 1 or 2: the number of tokens, groups or levels doubles with the scale.
    private static string Build(string shape, int scale)
    {
        var json = new StringBuilder("{\"$type\": \"number\"");
        switch (shape)
        {
            case "alias chain":
                Chain(json, 5_000 * scale, i => $"\"{{t{i - 1}}}\"");
                break;
            case "pointer chain":
                json.Append(", \"t0\": {\"$value\": 1}");
                for (var i = 1; i < 5_000 * scale; i++)
                {
                    json.Append(", \"t").Append(N(i)).Append("\": {\"$ref\": \"#/t").Append(N(i - 1)).Append("\"}");
                }

                break;
            case "aliases into one chain":
                var length = 5_000 * scale;
                Chain(json, length, i => $"\"{{t{i - 1}}}\"");
                for (var i = 0; i < length; i++)
                {
                    json.Append(", \"a").Append(N(i)).Append("\": {\"$value\": \"{t").Append(N(length - 1)).Append("}\"}");
                }

                break;
            case "cycle":
                var size = 5_000 * scale;
                for (var i = 0; i < size; i++)
                {
                    json.Append(", \"t").Append(N(i)).Append("\": {\"$value\": \"{t").Append(N((i + 1) % size)).Append("}\"}");
                }

                break;
            case "pointer diamond":
                // Every level's value points twice at the level below it, so a walk without memory takes 2^levels steps.
                json.Append(", \"d\": {\"$type\": \"x-raw\", \"t0\": {\"$value\": [1]}");
                for (var i = 1; i < 5_000 * scale; i++)
                {
                    json.Append(", \"t").Append(N(i)).Append("\": {\"$value\": {\"a\": {\"$ref\": \"#/d/t").Append(N(i - 1))
                        .Append("/$value\"}, \"b\": {\"$ref\": \"#/d/t").Append(N(i - 1)).Append("/$value\"}}}");
                }

                json.Append('}');
                break;
            case "extends fan-out":
                json.Append(", \"base\": {");
                for (var i = 0; i < 50; i++)
                {
                    json.Append(i == 0 ? string.Empty : ", ").Append("\"m").Append(N(i)).Append("\": {\"$value\": ").Append(N(i)).Append('}');
                }

                json.Append('}');
                for (var i = 0; i < 100 * scale; i++)
                {
                    json.Append(", \"g").Append(N(i)).Append("\": {\"$extends\": \"{base}\"}");
                }

                break;
            case "extends chain":
            case "extends chain past the limit":
                // Level i inherits every token above it, so the inherited tokens, the output, grow with the square of the
                // levels; the work may grow with them, but no faster. Past the limit (the merge cap trips at 330 levels of
                // this chain, so 400 is just past it) the output stops growing that way.
                json.Append(", \"g0\": {\"m0\": {\"$value\": 0}}");
                for (var i = 1; i < (shape == "extends chain" ? 100 : 400) * scale; i++)
                {
                    json.Append(", \"g").Append(N(i)).Append("\": {\"$extends\": \"{g").Append(N(i - 1)).Append("}\", \"m").Append(N(i))
                        .Append("\": {\"$value\": ").Append(N(i)).Append("}}");
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
        }

        return json.Append('}').ToString();
    }

    private static void Chain(StringBuilder json, int length, Func<int, string> value)
    {
        json.Append(", \"t0\": {\"$value\": 1}");
        for (var i = 1; i < length; i++)
        {
            json.Append(", \"t").Append(N(i)).Append("\": {\"$value\": ").Append(value(i)).Append('}');
        }
    }

    // What each shape resolves to, so a shape that stopped resolving cannot pass as cheap.
    private static void Expect(string shape, ResolvedTokens resolved, int scale)
    {
        switch (shape)
        {
            case "alias chain":
            case "pointer chain":
                resolved.Errors.ShouldBeEmpty(shape);
                resolved.TryGet("t" + N((5_000 * scale) - 1), out var end).ShouldBeTrue();
                end.Value!.Value.GetRawText().ShouldBe("1");
                break;
            case "aliases into one chain":
                resolved.Errors.ShouldBeEmpty(shape);
                resolved.TryGet("a0", out var first).ShouldBeTrue();
                first.Value!.Value.GetRawText().ShouldBe("1");
                break;
            case "cycle":
                resolved.Errors.Count.ShouldBe(5_000 * scale, shape);
                resolved.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.CircularAlias, shape);
                break;
            case "pointer diamond":
                resolved.Errors.Where(e => e.Kind != TokenErrorKind.UnknownType).ShouldBeEmpty(shape);
                resolved.TryGet("d.t" + N((5_000 * scale) - 1), out var top).ShouldBeTrue();
                top.IsBroken.ShouldBeFalse(shape);
                break;
            case "extends fan-out":
                resolved.Errors.ShouldBeEmpty(shape);
                resolved.TryGet("g" + N((100 * scale) - 1) + ".m49", out var inherited).ShouldBeTrue();
                inherited.Value!.Value.GetRawText().ShouldBe("49");
                break;
            case "extends chain":
                resolved.Errors.ShouldBeEmpty(shape);
                resolved.TryGet("g" + N((100 * scale) - 1) + ".m0", out var deepest).ShouldBeTrue();
                deepest.Value!.Value.GetRawText().ShouldBe("0");
                break;
            case "extends chain past the limit":
                resolved.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.ExtendsTooLarge], shape);
                break;
        }
    }

    private static string N(int i) => i.ToString(CultureInfo.InvariantCulture);
}

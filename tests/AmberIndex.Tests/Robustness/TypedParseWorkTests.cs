using System;
using System.Linq;
using System.Text;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The typed parse stays linear on hostile input (QA on PR #44, B1): a typed value is parsed once per place it is written
/// and kind, and every token whose value is that place, by a pointer into another token's value or as an inherited copy
/// through <c>$extends</c>, shares the result. Without that, a few hundred small tokens each re-parse one large value.
/// </summary>
public sealed class TypedParseWorkTests
{
    private const int GuardSeconds = Guard.HangSeconds;
    private const int Tokens = 400;
    private const int Names = 20_000;

    [Fact]
    public void Many_pointers_into_one_large_value_parse_it_once()
    {
        var json = new StringBuilder("{\"h\": {\"$type\": \"border\", \"$value\": {\"names\": ").Append(LargeFamily()).Append("}}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"f").Append(i).Append("\": {\"$type\": \"fontFamily\", \"$ref\": \"#/h/$value/names\"}");
        }

        var set = Resolve(json.Append('}').ToString());

        set.TryGetFontFamily("f" + (Tokens - 1), out var family).ShouldBeTrue();
        family.Names.Count.ShouldBe(Names);
    }

    [Fact]
    public void Many_inherited_copies_of_one_large_value_parse_it_once()
    {
        var json = new StringBuilder("{\"base\": {\"t\": {\"$type\": \"fontFamily\", \"$value\": ").Append(LargeFamily()).Append("}}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"g").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var set = Resolve(json.Append('}').ToString());

        set.Errors.ShouldBeEmpty();
        set.TryGetFontFamily("g" + (Tokens - 1) + ".t", out var family).ShouldBeTrue();
        family.Names.Count.ShouldBe(Names);
    }

    // QA B1b: the {"$ref"} sites written in one place are listed once for every pointer into it, not once per pointer.
    [Fact]
    public void Many_pointers_into_one_place_full_of_refs_list_its_sites_once()
    {
        var json = new StringBuilder("{\"s\": {\"$type\": \"fontFamily\", \"$value\": \"x\"}, \"holder\": {\"$type\": \"x-raw\", \"$value\": {\"ff\": ")
            .Append(Refs("#/s/$value")).Append("}}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"t").Append(i).Append("\": {\"$type\": \"fontFamily\", \"$value\": {\"$ref\": \"#/holder/$value/ff\"}}");
        }

        var set = Resolve(json.Append('}').ToString());

        set.TryGetFontFamily("t" + (Tokens - 1), out var family).ShouldBeTrue();
        family.Names.Count.ShouldBe(Names);
    }

    // QA B1b: the sites inside an array a color's components stand for are listed once, not once per inherited copy.
    [Fact]
    public void Many_inherited_copies_of_components_full_of_refs_list_their_sites_once()
    {
        var json = new StringBuilder("{\"n\": {\"$type\": \"number\", \"$value\": 0.5}, \"h\": {\"$type\": \"x-raw\", \"$value\": {\"arr\": ")
            .Append(Refs("#/n/$value")).Append("}}, \"base\": {\"$type\": \"color\", \"c\": {\"$value\": {\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/h/$value/arr\"}}}}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"g").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var set = Resolve(json.Append('}').ToString());

        // Twenty thousand components are the wrong count: every copy reports it, from one shared parse.
        set.Errors.Count(e => e.Kind == TokenErrorKind.TypeMismatch).ShouldBe(Tokens + 1);
    }

    // F10.4: a composite's own sites and its references are listed once per written token and type, shared by its inherited
    // copies, so many $extends copies of a shadow holding many aliases do not each list them again.
    [Fact]
    public void Many_inherited_copies_of_a_composite_full_of_aliases_list_them_once()
    {
        var json = new StringBuilder("{\"one\": {\"$type\": \"shadow\", \"$value\": {\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}, ")
            .Append("\"offsetX\": {\"value\": 1, \"unit\": \"px\"}, \"offsetY\": {\"value\": 1, \"unit\": \"px\"}, \"blur\": {\"value\": 1, \"unit\": \"px\"}, \"spread\": {\"value\": 1, \"unit\": \"px\"}}}, ")
            .Append("\"base\": {\"$type\": \"shadow\", \"s\": {\"$value\": [").Append(string.Join(", ", Enumerable.Repeat("\"{one}\"", Names / 4))).Append("]}}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"g").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var set = Resolve(json.Append('}').ToString(), Tokens * 8192L);

        set.Errors.ShouldBeEmpty();
        set.GetShadow("g" + (Tokens - 1) + ".s").Shadows.Count.ShouldBe(Names / 4);
    }

    // F10.4: substituting a long chain of shadow aliases (each an array of one alias to the next) ends without recursion,
    // each place substituted once.
    [Fact]
    public void A_long_chain_of_element_aliases_is_substituted_without_recursion()
    {
        const int Chain = 20_000;
        var json = new StringBuilder("{\"end\": {\"$type\": \"shadow\", \"$value\": {\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}, ")
            .Append("\"offsetX\": {\"value\": 1, \"unit\": \"px\"}, \"offsetY\": {\"value\": 1, \"unit\": \"px\"}, \"blur\": {\"value\": 1, \"unit\": \"px\"}, \"spread\": {\"value\": 1, \"unit\": \"px\"}}}");
        for (var i = 0; i < Chain; i++)
        {
            json.Append(", \"s").Append(i).Append("\": {\"$type\": \"shadow\", \"$value\": [\"{").Append(i + 1 < Chain ? "s" + (i + 1) : "end").Append("}\"]}");
        }

        // Linear: the tokens are short, so the bound counts a fixed amount per token (about 6.5 KiB is measured; one
        // substituted copy of the chain per token would be quadratic, gigabytes here).
        var set = Resolve(json.Append('}').ToString(), Chain * 8192L);

        set.Errors.ShouldBeEmpty();
        set.GetShadow("s0").Shadows.Single().Blur.Value.ShouldBe(1);
    }

    private static string Refs(string pointer) =>
        "[" + string.Join(", ", Enumerable.Repeat("{\"$ref\": \"" + pointer + "\"}", Names)) + "]";

    private static string LargeFamily() =>
        "[" + string.Join(", ", Enumerable.Range(0, Names).Select(i => "\"F" + i + "\"")) + "]";

    // Under the guard on every target; on net10.0 also within a budget linear in the file (what one parse of the large
    // value and the per-token bookkeeping take, with room to spare, far below one parse per token) plus extra.
    private static TokenSet Resolve(string json, long extra = 0)
    {
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        var allocated = Guard.Within(GuardSeconds, () =>
        {
#if NET
            var before = GC.GetAllocatedBytesForCurrentThread();
            set.AddLayer(document);
            return GC.GetAllocatedBytesForCurrentThread() - before;
#else
            set.AddLayer(document);
            return 0L;
#endif
        });
#if NET
        allocated.ShouldBeLessThan((64L * json.Length) + (16L * 1024 * 1024) + extra);
#endif
        return set;
    }
}

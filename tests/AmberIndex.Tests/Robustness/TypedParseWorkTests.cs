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
    private const int GuardSeconds = 20;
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

        var set = Resolve(json.Append('}').ToString(), out var allocated, out var length);

        set.TryGetFontFamily("f" + (Tokens - 1), out var family).ShouldBeTrue();
        family.Names.Count.ShouldBe(Names);
        allocated.ShouldBeLessThan(Budget(length));
    }

    [Fact]
    public void Many_inherited_copies_of_one_large_value_parse_it_once()
    {
        var json = new StringBuilder("{\"base\": {\"t\": {\"$type\": \"fontFamily\", \"$value\": ").Append(LargeFamily()).Append("}}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"g").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var set = Resolve(json.Append('}').ToString(), out var allocated, out var length);

        set.Errors.ShouldBeEmpty();
        set.TryGetFontFamily("g" + (Tokens - 1) + ".t", out var family).ShouldBeTrue();
        family.Names.Count.ShouldBe(Names);
        allocated.ShouldBeLessThan(Budget(length));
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

        var set = Resolve(json.Append('}').ToString(), out var allocated, out var length);

        set.TryGetFontFamily("t" + (Tokens - 1), out var family).ShouldBeTrue();
        family.Names.Count.ShouldBe(Names);
        allocated.ShouldBeLessThan(Budget(length));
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

        var set = Resolve(json.Append('}').ToString(), out var allocated, out var length);

        // Twenty thousand components are the wrong count: every copy reports it, from one shared parse.
        set.Errors.Count(e => e.Kind == TokenErrorKind.TypeMismatch).ShouldBe(Tokens + 1);
        allocated.ShouldBeLessThan(Budget(length));
    }

    private static string Refs(string pointer) =>
        "[" + string.Join(", ", Enumerable.Repeat("{\"$ref\": \"" + pointer + "\"}", Names)) + "]";

    // Linear in the file: what one parse of the large value and the per-token bookkeeping take, with room to spare, far
    // below one parse per token.
    private static long Budget(int length) => (64L * length) + (16L * 1024 * 1024);

    private static string LargeFamily() =>
        "[" + string.Join(", ", Enumerable.Range(0, Names).Select(i => "\"F" + i + "\"")) + "]";

    private static TokenSet Resolve(string json, out long allocated, out int length)
    {
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        length = json.Length;
        allocated = Guard.Within(GuardSeconds, () =>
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
        return set;
    }
}

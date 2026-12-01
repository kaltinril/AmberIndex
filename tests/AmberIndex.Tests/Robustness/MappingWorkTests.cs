using System;
using System.Linq;
using System.Text;
using AmberIndex.Mapping;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Phase 06: a generated mapper's work stays linear in the file on hostile input. Its reads are by name (a hash lookup);
/// a case-insensitive match scans the group once per member; the unmatched-token report walks the base group once; a
/// live binding compares each change path with each member's path in place, building no strings.
/// </summary>
public sealed class MappingWorkTests
{
    private const int GuardSeconds = 20;
    private const int Names = 20_000;
    private const int Members = 20;

    [Fact]
    public void Case_insensitive_matching_and_the_unmatched_report_over_a_huge_group_stay_linear()
    {
        var json = new StringBuilder("{\"G\": {");
        for (var i = 0; i < Names; i++)
        {
            // Names close to the members' that none of them reads, so each member scans the whole group; and a deep chain.
            json.Append(i == 0 ? string.Empty : ", ").Append("\"m").Append(i % Members).Append('x').Append(i).Append("\": {\"$type\": \"number\", \"$value\": 1}");
        }

        json.Append(", \"deep\": ").Append(string.Concat(Enumerable.Repeat("{\"d\": ", 50))).Append("{\"$type\": \"number\", \"$value\": 1}").Append('}', 50).Append("}}");
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(json.ToString()));
        var names = Enumerable.Range(0, Members).Select(i => "M" + i).ToArray();
        var shape = new TokenMappingShape(names, names, new string?[Members], new TokenMappingShape?[Members], ignoreCase: true);
        var scope = set.Scope("G");
        var before = GC.GetAllocatedBytesForCurrentThread();

        var unmatched = Guard.Within(GuardSeconds, () =>
        {
            var c = new TokenMappingCollector(null);
            for (var i = 0; i < Members; i++)
            {
                c.Find(scope, names[i], null, ignoreCase: true, required: false, i, names[i], out _);
            }

            return c.ToResult(shape, scope).UnmatchedTokens;
        });

        unmatched.Count.ShouldBe(Names + 1);
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(json.Length * 64L);
    }

#if NET
    [Fact]
    public void A_binding_matches_a_huge_change_against_its_members_without_allocating()
    {
        var before = new StringBuilder("{\"Boss\": {");
        var after = new StringBuilder("{\"Boss\": {");
        for (var i = 0; i < Names; i++)
        {
            var separator = i == 0 ? string.Empty : ", ";
            before.Append(separator).Append("\"t").Append(i).Append("\": {\"$type\": \"number\", \"$value\": 1}");
            after.Append(separator).Append("\"t").Append(i).Append("\": {\"$type\": \"number\", \"$value\": 2}");
        }

        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(before.Append("}}").ToString()));
        TokenSetChangedEventArgs? change = null;
        set.Changed += e => change = e;
        set.Reload(0, after.Append("}}").ToString());
        change.ShouldNotBeNull().Changes.Count.ShouldBe(Names);
        var scope = set.Scope("Boss");
        var names = Enumerable.Range(0, Members).Select(i => "Absent" + i).ToArray();
        var found = 0;

        var bytes = Allocation.Least(() =>
        {
            var c = new TokenMappingCollector(change);
            for (var i = 0; i < Members; i++)
            {
                found += c.Find(scope, names[i], null, false, false, i, names[i], out _) ? 1 : 0;
            }
        });

        // Untouched members are recorded as not read again, so only that list may allocate.
        bytes.ShouldBeLessThan(1024);
        found.ShouldBe(0);
    }
#endif
}

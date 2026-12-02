using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Platform;

/// <summary>
/// T14.2.1: the reads a game makes every frame allocate nothing, on a hit and on a miss, and a reload that changes no
/// resolved value raises no event (so builds no event payload). The typed hits and the GetSingle hit have their own guards (TypedValueRulingTests,
/// DimensionAccessorTests, TokenSetQueryTests); these cover the rest.
/// </summary>
public sealed class PerFrameAllocationTests
{
    private const string Json = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Boss": { "Speed": { "$value": "{Enemy.Speed}" } }
          },
          "size": { "gap": { "$type": "dimension", "$value": { "value": 8, "unit": "px" } } },
          "color": { "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } } }
        }
        """;

    [Fact]
    public void A_miss_allocates_nothing_on_every_TryGet_read()
    {
#if NET
        var tokens = Set();
        var found = 0;

        var allocated = Support.Allocation.Least(() =>
        {
            found = 0;
            for (var i = 0; i < 1000; i++)
            {
                found += tokens.TryGetSingle("Enemy.Jump", out _) ? 1 : 0;
                found += tokens.TryGetDouble("Enemy.Jump", out _) ? 1 : 0;
                found += tokens.TryGetInt32("Enemy.Jump", out _) ? 1 : 0;
                found += tokens.TryGetDimension("size.missing", out _) ? 1 : 0;
                found += tokens.TryGetColor("color.missing", out _) ? 1 : 0;
                found += tokens.TryGetRaw("Enemy.Jump", out _) ? 1 : 0;

                // A token of another type is a miss for the typed read, too.
                found += tokens.TryGetDimension("Enemy.Speed", out _) ? 1 : 0;
                found += tokens.TryGetSingle("size.gap", out _) ? 1 : 0;
            }
        });

        allocated.ShouldBe(0L);
        found.ShouldBe(0);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    [Fact]
    public void GetInt32_GetRaw_and_the_alias_and_typed_reads_allocate_nothing_on_a_hit()
    {
#if NET
        var tokens = Set();
        var total = 0d;

        var allocated = Support.Allocation.Least(() =>
        {
            total = 0d;
            for (var i = 0; i < 1000; i++)
            {
                total += tokens.GetInt32("Enemy.Speed");
                total += tokens.GetSingle("Enemy.Boss.Speed");
                total += tokens.GetDimension("size.gap").Value;
                total += tokens.GetColor("color.accent").Component1 ?? 0;
                total += tokens.GetRaw("color.accent").Utf8.Length;
            }
        });

        allocated.ShouldBe(0L);
        total.ShouldBe(1000 * (120 + 120 + 8 + 0.5 + 51));
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    [Fact]
    public void A_reload_that_changes_no_resolved_value_raises_no_event()
    {
        var tokens = Set();
        var handle = tokens.Single("Enemy.Boss.Speed");
        var events = 0;
        tokens.Changed += _ => events++;
        handle.Changed += (_, _) => events++;

        tokens.Reload(0, Json);
        tokens.Reload(0, Json.Replace("\"$value\": 120", "\"$value\":   1.2e2"));

        events.ShouldBe(0);
        handle.Value.ShouldBe(120f);
    }

    private static TokenSet Set()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(Json));
        tokens.Errors.ShouldBeEmpty();
        return tokens;
    }
}

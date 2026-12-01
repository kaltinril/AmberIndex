using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AmberIndex.Mapping;
using AmberIndex.Reflection.Tests.Support;
using Shouldly;
using Xunit;
using Boss = AmberIndex.Reflection.Tests.Models.Boss;
using Records = AmberIndex.Reflection.Tests.Models.Records;
using Typed = AmberIndex.Reflection.Tests.Models.Typed;

namespace AmberIndex.Reflection.Tests;

/// <summary>
/// Robustness for the reflection reader, a new token-to-object entry point: token files built from hostile values (the
/// wrong type, a group where a token is expected, a token where a group is, numbers out of every range, broken and
/// circular aliases, non-standard types) never make Populate, Create or a binding throw, and the generated mapper, the
/// independent route, gives the same result and the same object every time. Each case draws from its own seed, printed
/// on failure.
/// </summary>
public sealed class HostileInputTests
{
    private const int Cases = 400;

    private static readonly ulong[] Seeds = [1, 0x5EED, 0xA3B1C4D5E6F70819, 20261130];

    private static readonly string[] Values =
    [
        """{"$type": "number", "$value": 3}""",
        """{"$type": "number", "$value": -0}""",
        """{"$type": "number", "$value": 1.5}""",
        """{"$type": "number", "$value": 1e300}""",
        """{"$type": "number", "$value": -2147483649}""",
        """{"$type": "number", "$value": 18446744073709551616}""",
        """{"$type": "number", "$value": "{Boss.Speed}"}""",
        """{"$type": "number", "$value": "{Nope}"}""",
        """{"$type": "number", "$value": "{Loop.A}"}""",
        """{"$type": "number", "$value": [1, 2]}""",
        """{"$type": "number", "$value": {"a": 1}}""",
        """{"$value": 2}""",
        """{"$type": "string", "$value": "text"}""",
        """{"$type": "boolean", "$value": true}""",
        """{"$type": "duration", "$value": {"value": 400, "unit": "ms"}}""",
        """{"$type": "duration", "$value": {"value": 1e300, "unit": "s"}}""",
        """{"$type": "duration", "$value": {"value": 1, "unit": "years"}}""",
        """{"$type": "dimension", "$value": {"value": 4, "unit": "px"}}""",
        """{"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}""",
        """{"$type": "color", "$value": {"colorSpace": "srgb", "components": [1]}}""",
        """{"$type": "fontFamily", "$value": ["A", "B"]}""",
        """{"$type": "fontFamily", "$value": "Inter"}""",
        """{"$type": "fontWeight", "$value": 1001}""",
        """{"Inner": {"$type": "number", "$value": 1}}""",
        """{}""",
    ];

    // Every leaf the three models read, below "Root"; a case gives each a random value or leaves it out.
    private static readonly string[] Paths =
    [
        "Speed", "Health", "OpeningPhase", "WindUp", "ShadowOffset", "Tint", "Eye.Spread", "Eye.BlinkRate", "Limbs.Left.Reach",
        "Limbs.Left.Joints", "Limbs.Right", "Gravity", "Unused", "Size", "Flag", "Font", "Mistyped", "Duration", "Weight",
        "Family", "Gaps.Small", "Gaps.Big", "Weights.A", "Extra.B", "Arm.Reach", "Arm.Joints", "Arm.Weight", "Center.X",
        "Fixed.Y", "Legs.Left.Reach", "Legs.Right", "Eye", "Limbs", "Gaps",
    ];

    [Fact]
    public void Hostile_token_files_never_throw_and_map_as_the_generated_mapper_maps_them()
    {
        var reflection = new TokenReflectionContext();
        int withErrors = 0, withApplied = 0, total = 0;
        foreach (var seed in Seeds)
        {
            for (var i = 0; i < Cases; i++)
            {
                var caseSeed = seed ^ (ulong)i * 0x9E3779B97F4A7C15;
                var json = Document(caseSeed);
                try
                {
                    var set = new TokenSet();
                    set.AddLayer(TokenDocument.Load(json));

                    var boss = Compare(new Boss.BossEnemyAnimation(), new Boss.BossEnemyAnimation(), t => reflection.Populate(t, set, "Root"), t => Boss.GameTokenContext.Populate(t, set, "Root"));
                    Compare(new Typed.Boss(), new Typed.Boss(), t => reflection.Populate(t, set, "Root"), t => Typed.Context.Populate(t, set, "Root"));
                    Compare(new Records.Body(), new Records.Body(), t => reflection.Populate(t, set, "Root"), t => Records.Context.Populate(t, set, "Root"));
                    Same.Result(reflection.Create(set, "Root", out Records.Body created), Records.Context.Create(set, "Root", out Records.Body generated));
                    Same.State(created, generated);
                    Same.Result(reflection.Create(set, "Root.Arm", out Records.Limb limb), Records.Context.Create(set, "Root.Arm", out Records.Limb generatedLimb));
                    Same.State(limb, generatedLimb);

                    total++;
                    withErrors += boss.Errors.Count > 0 ? 1 : 0;
                    withApplied += boss.AppliedMembers.Count >= 4 ? 1 : 0;
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException("Seed " + caseSeed.ToString(CultureInfo.InvariantCulture) + " failed on:\n" + json, exception);
                }
            }
        }

        // Not vacuous: the drawn files both break members and leave enough of them readable.
        total.ShouldBe(Seeds.Length * Cases);
        withErrors.ShouldBeGreaterThan(total / 2);
        withApplied.ShouldBeGreaterThan(total / 10);
    }

    // A binding follows a stream of hostile reloads without throwing, applying what the generated binding applies.
    [Fact]
    public void A_binding_follows_hostile_reloads_as_the_generated_binding_does()
    {
        var reflection = new TokenReflectionContext();
        var reflectedSet = new TokenSet();
        var generatedSet = new TokenSet();
        reflectedSet.AddLayer(TokenDocument.Load(Document(7)));
        generatedSet.AddLayer(TokenDocument.Load(Document(7)));
        var reflectedBoss = new Boss.BossEnemyAnimation();
        var generatedBoss = new Boss.BossEnemyAnimation();
        using var reflected = reflection.Bind(reflectedBoss, reflectedSet, "Root");
        using var generated = Boss.GameTokenContext.Bind(generatedBoss, generatedSet, "Root");
        var applied = 0;

        for (ulong i = 0; i < 300; i++)
        {
            var json = Document(i * 0xD1B54A32D192ED03 + 11);
            reflectedSet.Reload(0, json);
            generatedSet.Reload(0, json);
            Same.Result(reflected.Last, generated.Last);
            Same.State(reflectedBoss, generatedBoss);
            applied += reflected.Last.AppliedMembers.Count;
        }

        applied.ShouldBeGreaterThan(300);
    }

    // A token file with a random value at each path (or none), nested into groups below "Root", plus an alias cycle.
    private static string Document(ulong seed)
    {
        var random = new SplitMix(seed);
        var root = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var path in Paths)
        {
            if (random.Next(4) == 0)
            {
                continue;
            }

            var names = path.Split('.');
            var group = root;
            var blocked = false;
            for (var i = 0; i < names.Length - 1 && !blocked; i++)
            {
                if (!group.TryGetValue(names[i], out var child))
                {
                    child = new SortedDictionary<string, object>(StringComparer.Ordinal);
                    group[names[i]] = child;
                }

                if (child is SortedDictionary<string, object> next)
                {
                    group = next;
                }
                else
                {
                    blocked = true;
                }
            }

            if (!blocked && !group.ContainsKey(names[names.Length - 1]))
            {
                group[names[names.Length - 1]] = Values[random.Next(Values.Length)];
            }
        }

        var text = new StringBuilder("{\"Loop\": {\"A\": {\"$type\": \"number\", \"$value\": \"{Loop.B}\"}, \"B\": {\"$type\": \"number\", \"$value\": \"{Loop.A}\"}}, \"Boss\": {\"Speed\": {\"$type\": \"number\", \"$value\": 5}}, \"Root\": ");
        Write(text, root);
        return text.Append('}').ToString();
    }

    private static void Write(StringBuilder text, SortedDictionary<string, object> group)
    {
        text.Append('{');
        var first = true;
        foreach (var pair in group)
        {
            text.Append(first ? string.Empty : ", ").Append('"').Append(pair.Key).Append("\": ");
            if (pair.Value is string json)
            {
                text.Append(json);
            }
            else
            {
                Write(text, (SortedDictionary<string, object>)pair.Value);
            }

            first = false;
        }

        text.Append('}');
    }

    private static TokenMappingResult Compare<T>(T reflectedTarget, T generatedTarget, Func<T, TokenMappingResult> reflect, Func<T, TokenMappingResult> generate)
    {
        var reflected = reflect(reflectedTarget);
        Same.Result(reflected, generate(generatedTarget));
        Same.State(reflectedTarget, generatedTarget);
        return reflected;
    }

    // SplitMix64, as tests/AmberIndex.Tests/Support/SplitMix64.cs: the same draws on every target.
    private sealed class SplitMix(ulong seed)
    {
        private ulong state = seed;

        public int Next(int bound)
        {
            state += 0x9E3779B97F4A7C15;
            var z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return (int)((z ^ (z >> 31)) % (ulong)bound);
        }
    }
}

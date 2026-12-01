using System;
using System.Collections;
using System.Linq;
using AmberIndex.Mapping;
using Shouldly;
using Xunit;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Phase 06, F06.9 (T06.9.1), with the mapper half of Phase 10's T10.6.1: the owner's example end to end. A
/// <c>BossEnemyAnimation</c> built on official DTCG types only (numbers into floats, ints and an enum; a duration into a
/// <see cref="TimeSpan"/>; a dimension; a color through a converter; nested eye and limb groups; an absolute path) is
/// read from a layered set (base plus <c>Hard.tokens.json</c>) and kept up to date when a layer reloads. The models and
/// files double as the documentation sample (Phase 15).
/// </summary>
public sealed class BossEnemyAnimationTests
{
    private const string Models = """
        namespace Game
        {
            public enum AttackPhase { Idle = 0, WindUp = 1, Strike = 2, Recover = 3 }

            public struct Rgba
            {
                public float R;
                public float G;
                public float B;
                public float A;
            }

            // An engine color (an XNA Color, say) comes in through the consumer's converter.
            public sealed class RgbaConverter : ITokenConverter<Rgba, TokenColor>
            {
                public TokenColor ToToken(Rgba value) => new TokenColor(TokenColorSpace.Srgb, value.R, value.G, value.B, value.A);

                public Rgba FromToken(TokenColor value) => new Rgba { R = (float)(value.Component0 ?? 0), G = (float)(value.Component1 ?? 0), B = (float)(value.Component2 ?? 0), A = (float)value.Alpha };
            }

            public sealed class EyeAnimation
            {
                public float Spread { get; set; }

                public float BlinkRate { get; set; }
            }

            public sealed class LimbAnimation
            {
                public float Reach { get; set; }

                public int Joints { get; set; }
            }

            public sealed class BossEnemyAnimation
            {
                public float Speed { get; set; }

                public int Health { get; set; }

                public AttackPhase OpeningPhase { get; set; }

                public TimeSpan WindUp { get; set; }

                public TokenDimension ShadowOffset { get; set; }

                [TokenConverter(typeof(RgbaConverter))]
                public Rgba Tint { get; set; }

                public EyeAnimation Eye { get; set; } = new EyeAnimation();

                public Dictionary<string, LimbAnimation> Limbs { get; set; } = new Dictionary<string, LimbAnimation>();

                [TokenPath("Shared.Gravity")]
                public float Gravity { get; set; }

                public float Unused { get; set; } = 42;
            }

            [TokenMappable(typeof(BossEnemyAnimation))]
            public static partial class GameTokenContext { }
        }
        """;

    private const string Base = """
        {
          "Shared": { "Gravity": { "$type": "number", "$value": 9.8 } },
          "Boss": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Health": { "$value": 300 },
            "OpeningPhase": { "$value": 1 },
            "WindUp": { "$type": "duration", "$value": { "value": 400, "unit": "ms" } },
            "ShadowOffset": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
            "Tint": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } },
            "Eye": { "Spread": { "$value": 1.5 }, "BlinkRate": { "$value": "{Boss.Speed}" } },
            "Limbs": {
              "Left": { "Reach": { "$value": 2 }, "Joints": { "$value": 3 } },
              "Right": { "Reach": { "$value": 2.5 }, "Joints": { "$value": 4 } }
            },
            "Taunt": { "$value": 7 }
          }
        }
        """;

    private const string Hard = """
        {
          "Boss": {
            "Health": { "$type": "number", "$value": 600 },
            "WindUp": { "$type": "duration", "$value": { "value": 0.25, "unit": "s" } }
          }
        }
        """;

    [Fact]
    public void A_boss_maps_from_a_layered_set_and_follows_a_reload()
    {
        var assembly = TokenMappingTests.Compile(Models);
        var context = assembly.GetType("Game.GameTokenContext")!;
        var bossType = assembly.GetType("Game.BossEnemyAnimation")!;
        var set = TokenMappingTests.Set(Base, Hard);
        dynamic boss = Activator.CreateInstance(bossType)!;

        using var binding = (TokenBinding)TokenMappingTests.Method(context, "Bind", bossType, typeof(TokenSet), typeof(string)).Invoke(null, [boss, set, "Boss"])!;

        var result = binding.Initial;
        result.Errors.ShouldBeEmpty();
        ((float)boss.Speed).ShouldBe(120f);
        ((int)boss.Health).ShouldBe(600);
        ((object)boss.OpeningPhase).ToString().ShouldBe("WindUp");
        ((TimeSpan)boss.WindUp).ShouldBe(TimeSpan.FromMilliseconds(250));
        ((TokenDimension)boss.ShadowOffset).ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
        ((float)boss.Tint.R).ShouldBe(1f);
        ((float)boss.Eye.Spread).ShouldBe(1.5f);
        ((float)boss.Eye.BlinkRate).ShouldBe(120f);
        ((float)boss.Limbs["Right"].Reach).ShouldBe(2.5f);
        ((int)boss.Limbs["Right"].Joints).ShouldBe(4);
        ((int)((ICollection)boss.Limbs).Count).ShouldBe(2);
        ((float)boss.Gravity).ShouldBe(9.8f);
        ((float)boss.Unused).ShouldBe(42f);
        result.UnmatchedMembers.ShouldBe(["BossEnemyAnimation.Unused"]);
        result.UnmatchedTokens.ShouldBe(["Boss.Taunt"]);
        result.AppliedMembers.ShouldContain("EyeAnimation.BlinkRate");

        set.Reload(1, Hard.Replace("0.25", "0.5", StringComparison.Ordinal).Replace(
            "\"Health\"", "\"Tint\": { \"$type\": \"color\", \"$value\": { \"colorSpace\": \"srgb\", \"components\": [0, 0, 1] } },\n    \"Health\"", StringComparison.Ordinal));

        ((TimeSpan)boss.WindUp).ShouldBe(TimeSpan.FromMilliseconds(500));
        ((float)boss.Tint.R).ShouldBe(0f);
        ((float)boss.Tint.B).ShouldBe(1f);
        ((int)boss.Health).ShouldBe(600);
        binding.Last.AppliedMembers.ShouldBe(["BossEnemyAnimation.WindUp", "BossEnemyAnimation.Tint"]);
        binding.Last.Errors.ShouldBeEmpty();
    }
}

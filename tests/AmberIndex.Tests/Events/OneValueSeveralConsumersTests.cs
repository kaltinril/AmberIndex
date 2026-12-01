using System.Collections.Generic;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// T08.7.1, the owner's example of why AmberIndex exists: one <c>Water.Submersion</c> number drives a reflection shader
/// parameter, a character's movement resistance and the switch to the swimming animation. Each stand-in consumer holds
/// its own handle and knows nothing of the others; a reload that changes the value reaches each exactly once.
/// </summary>
public sealed class OneValueSeveralConsumersTests
{
    private const string Water = """
        {
          "Water": {
            "$type": "number",
            "Submersion": { "$value": 0.35 },
            "SwimThreshold": { "$value": 0.6 }
          }
        }
        """;

    [Fact]
    public void A_reload_reaches_every_consumer_exactly_once()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(Water));
        var shader = new ReflectionShader(tokens);
        var movement = new MovementResistance(tokens);
        var animation = new AnimationSelector(tokens);

        shader.Parameter.ShouldBe(0.35f);
        movement.Factor.ShouldBe(1.7f, tolerance: 1e-6f);
        animation.Current.ShouldBe("walk");

        tokens.Reload(0, Water.Replace("\"$value\": 0.35", "\"$value\": 0.8"));

        shader.Updates.ShouldBe([0.8f]);
        movement.Updates.ShouldBe([2.6f], tolerance: 1e-6f);
        animation.Switches.ShouldBe(["swim"]);
    }

    // A reload that changes no resolved value reaches no consumer.
    [Fact]
    public void A_reload_that_changes_nothing_reaches_no_consumer()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(Water));
        var shader = new ReflectionShader(tokens);
        var movement = new MovementResistance(tokens);
        var animation = new AnimationSelector(tokens);

        tokens.Reload(0, Water.Replace("\"Submersion\": { \"$value\": 0.35 }", "\"Submersion\": {\"$value\":0.35}"));

        shader.Updates.ShouldBeEmpty();
        movement.Updates.ShouldBeEmpty();
        animation.Switches.ShouldBeEmpty();
    }

    // ShadowDusk's stand-in: the water reflection follows the submersion.
    private sealed class ReflectionShader
    {
        public ReflectionShader(TokenSet tokens)
        {
            var submersion = tokens.Single("Water.Submersion");
            Parameter = submersion.Value;
            submersion.Changed += (_, now) =>
            {
                Parameter = now;
                Updates.Add(now);
            };
        }

        public float Parameter { get; private set; }

        public List<float> Updates { get; } = [];
    }

    // The character's stand-in: deeper water slows it down.
    private sealed class MovementResistance
    {
        public MovementResistance(TokenSet tokens)
        {
            var submersion = tokens.Single("Water.Submersion");
            Factor = 1 + (2 * submersion.Value);
            submersion.Changed += (_, now) =>
            {
                Factor = 1 + (2 * now);
                Updates.Add(Factor);
            };
        }

        public float Factor { get; private set; }

        public List<float> Updates { get; } = [];
    }

    // The AnimationEditor's stand-in: swim once the submersion reaches a number threshold, itself a token.
    private sealed class AnimationSelector
    {
        private readonly SingleTokenHandle submersion;
        private readonly SingleTokenHandle threshold;

        public AnimationSelector(TokenSet tokens)
        {
            submersion = tokens.Single("Water.Submersion");
            threshold = tokens.Single("Water.SwimThreshold");
            Current = Choose();
            submersion.Changed += (_, _) => Update();
            threshold.Changed += (_, _) => Update();
        }

        public string Current { get; private set; }

        public List<string> Switches { get; } = [];

        private string Choose() => submersion.Value >= threshold.Value ? "swim" : "walk";

        private void Update()
        {
            var next = Choose();
            if (next != Current)
            {
                Current = next;
                Switches.Add(next);
            }
        }
    }
}

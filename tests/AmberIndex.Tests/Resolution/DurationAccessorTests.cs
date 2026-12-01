using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.2: <c>duration</c> tokens read through <see cref="TokenSet"/> as <see cref="TokenDuration"/> (spec 8.5), with the
/// accessor table of the other reads. A value-shape problem is an Error-class <see cref="TokenErrorKind.TypeMismatch"/>;
/// a unit other than <c>ms</c> and <c>s</c> the Violation <see cref="TokenErrorKind.UnknownUnit"/>, the token kept raw.
/// </summary>
public sealed class DurationAccessorTests
{
    private const string Json = """
        {"motion": {"$type": "duration", "fast": {"$value": {"value": 100, "unit": "ms"}}, "slow": {"$value": {"value": 0.5, "unit": "s"}},
          "zero": {"$value": {"value": 0, "unit": "ms"}}, "back": {"$value": {"value": -250, "unit": "ms"}},
          "alias": {"$value": "{motion.slow}"}, "pointer": {"$ref": "#/motion/fast"},
          "ref": {"$value": {"value": {"$ref": "#/n/$value"}, "unit": "s"}}},
         "n": {"$type": "number", "$value": 2}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void Ms_and_s_durations_and_their_aliases_resolve()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetDuration("motion.fast").ShouldBe(new TokenDuration(100, TokenDurationUnit.Milliseconds));
        Tokens.GetDuration("motion.slow").ShouldBe(new TokenDuration(0.5, TokenDurationUnit.Seconds));
        Tokens.GetDuration("motion.zero").ShouldBe(new TokenDuration(0, TokenDurationUnit.Milliseconds));
        Tokens.GetDuration("motion.alias").ShouldBe(new TokenDuration(0.5, TokenDurationUnit.Seconds));
        Tokens.GetDuration("motion.pointer").ShouldBe(new TokenDuration(100, TokenDurationUnit.Milliseconds));
        Tokens.GetDuration("motion.ref").ShouldBe(new TokenDuration(2, TokenDurationUnit.Seconds));
        Tokens.GetDuration(P("motion.fast")).Unit.ShouldBe(TokenDurationUnit.Milliseconds);
        Tokens.TryGetDuration("motion.slow", out var slow).ShouldBeTrue();
        slow.Value.ShouldBe(0.5);
        Tokens.TryGetDuration(P("motion.slow"), out _).ShouldBeTrue();
        Info(Tokens, "motion.fast").Kind.ShouldBe(TokenValueKind.Duration);
        Tokens.GetRaw("motion.ref").GetRawText().ShouldBe("""{"value": {"$ref": "#/n/$value"}, "unit": "s"}""");
    }

    // Spec 8.5 and Decisions (negative durations accepted, spec silent): converted to TimeSpan by the value type.
    [Fact]
    public void A_duration_converts_to_a_TimeSpan()
    {
        Tokens.GetDuration("motion.slow").ToTimeSpan().ShouldBe(TimeSpan.FromMilliseconds(500));
        Tokens.GetDuration("motion.fast").ToTimeSpan().ShouldBe(TimeSpan.FromMilliseconds(100));
        Tokens.GetDuration("motion.back").ToTimeSpan().ShouldBe(TimeSpan.FromMilliseconds(-250));
    }

    [Fact]
    public void A_missing_path_is_KeyNotFound_and_another_type_is_InvalidOperation()
    {
        Should.Throw<KeyNotFoundException>(() => Tokens.GetDuration("motion.missing"));
        Tokens.TryGetDuration("motion.missing", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDuration("n")).Message.ShouldContain("'number'", Case.Sensitive);
        Tokens.TryGetDuration("n", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetDimension("motion.fast")).Message.ShouldContain("'duration'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => Tokens.GetDuration((string)null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetDuration((string)null!, out _));
    }

    // Spec 8.5: value and unit are required; value is a number.
    [Theory]
    [InlineData("{\"value\": 200}")]
    [InlineData("{\"unit\": \"ms\"}")]
    [InlineData("{\"value\": \"200\", \"unit\": \"ms\"}")]
    [InlineData("{\"value\": 200, \"unit\": {\"not\": \"ref\"}}")]
    [InlineData("200")]
    public void A_value_that_is_not_a_duration_is_a_TypeMismatch_error(string value)
    {
        var json = "{\"t\": {\"$type\": \"duration\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t")], $"{value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("spec 8.5", Case.Sensitive);
            set.TryGetDuration("t", out _).ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData("sec")]
    [InlineData("MS")]
    public void An_unknown_unit_is_an_UnknownUnit_Violation_and_the_token_stays_raw(string unit)
    {
        var value = "{\"value\": 200, \"unit\": \"" + unit + "\"}";
        var json = "{\"t\": {\"$type\": \"duration\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.UnknownUnit, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")], $"strict: {strict}");
            set.Errors[0].Message.ShouldContain("ms or s", Case.Sensitive);
            set.GetRaw("t").GetRawText().ShouldBe(value);
            set.TryGetDuration("t", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void A_duration_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"d": {"$type": "duration", "$value": {"value": 3, "unit": "s"}}}""");
        set.AddLayer(TokenDocument.Load("""{"d": {"$type": "duration", "$value": {"unit": "s"}}}"""));

        set.GetDuration("d").ShouldBe(new TokenDuration(3, TokenDurationUnit.Seconds));
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.TypeMismatch, (int?)1)]);
    }

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue();
        return path;
    }
}

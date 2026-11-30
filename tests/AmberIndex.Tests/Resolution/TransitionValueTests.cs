using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>transition</c> type (spec 9.5): a <c>duration</c>, a <c>delay</c> and a <c>timingFunction</c>, parsed by
/// <see cref="TokenValueParsers.TryParseTransition"/>.
/// </summary>
public sealed class TransitionValueTests
{
    private const string Ms200 = "{\"value\": 200, \"unit\": \"ms\"}";
    private const string Ms0 = "{\"value\": 0, \"unit\": \"ms\"}";
    private const string Ease = "[0.5, 0, 1, 1]";

    [Fact]
    public void Spec_example_53_parses()
    {
        const string json = """
            {
              "duration": { "value": 200, "unit": "ms" },
              "delay": { "value": 0, "unit": "ms" },
              "timingFunction": [0.5, 0, 1, 1]
            }
            """;

        Parse(json, out var transition).ShouldBe("True None");

        transition.Duration.ShouldBe(new TokenDuration(200, TokenDurationUnit.Milliseconds));
        transition.Delay.ShouldBe(new TokenDuration(0, TokenDurationUnit.Milliseconds));
        transition.TimingFunction.ShouldBe(new TokenCubicBezier(0.5, 0, 1, 1));
    }

    [Fact]
    public void Negative_delay_is_accepted()
    {
        Parse(Transition(Ms200, "{\"value\": -0.1, \"unit\": \"s\"}", Ease), out var transition).ShouldBe("True None");

        transition.Delay.ShouldBe(new TokenDuration(-0.1, TokenDurationUnit.Seconds));
    }

    [Theory]
    [InlineData("{\"delay\": " + Ms0 + ", \"timingFunction\": " + Ease + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"duration\": " + Ms200 + ", \"timingFunction\": " + Ease + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"duration\": " + Ms200 + ", \"delay\": " + Ms0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"duration\": 200, \"delay\": " + Ms0 + ", \"timingFunction\": " + Ease + "}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"duration\": " + Ms200 + ", \"delay\": " + Ms0 + ", \"timingFunction\": [0.5, 0, 1]}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"duration\": " + Ms200 + ", \"delay\": " + Ms0 + ", \"timingFunction\": [1.5, 0, 1, 1]}", nameof(ValueParseError.OutOfRange))]
    [InlineData("{\"duration\": " + Ms200 + ", \"delay\": " + Ms0 + ", \"timingFunction\": \"ease-in\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[" + Ms200 + "]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("200", nameof(ValueParseError.WrongJsonKind))]
    public void Invalid_transition_is_rejected_with_the_reason(string json, string expected)
    {
        Parse(json, out _).ShouldBe("False " + expected);
    }

    [Fact]
    public void Spec_9_5_TransitionMissingDelayIsReported()
    {
        Parse("{\"duration\": " + Ms200 + ", \"timingFunction\": " + Ease + "}", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_5_TransitionDurationDimensionIsReported()
    {
        // A dimension's px is not a duration unit: the Violation-class UnknownUnit, which keeps the token raw.
        Parse(Transition("{\"value\": 200, \"unit\": \"px\"}", Ms0, Ease), out _).ShouldBe("False UnknownUnit");
    }

    [Fact]
    public void Spec_9_5_TransitionDelayNumberIsReported()
    {
        Parse(Transition(Ms200, "0", Ease), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_5_TransitionTimingFunctionThreeNumbersIsReported()
    {
        Parse(Transition(Ms200, Ms0, "[0.5, 0, 1]"), out _).ShouldBe("False WrongArrayLength");
    }

    [Fact]
    public void Legacy_duration_string_parses_with_the_warning()
    {
        Parse(Transition("\"200ms\"", Ms0, Ease), out var transition).ShouldBe("True LegacyStringForm");

        transition.Duration.ShouldBe(new TokenDuration(200, TokenDurationUnit.Milliseconds));
    }

    [Fact]
    public void Spec_9_2_CompositeWithExtraSubValueIsReported()
    {
        Parse("{\"duration\": " + Ms200 + ", \"delay\": " + Ms0 + ", \"timingFunction\": " + Ease + ", \"property\": \"opacity\"}", out _).ShouldBe("True UnknownMember");
    }

    [Fact]
    public void Equality_compares_every_member_as_written()
    {
        var transition = new TokenTransition(new TokenDuration(1000, TokenDurationUnit.Milliseconds), new TokenDuration(0, TokenDurationUnit.Milliseconds), new TokenCubicBezier(0, 0, 1, 1));

        (transition == new TokenTransition(transition.Duration, transition.Delay, transition.TimingFunction),
                transition.GetHashCode() == new TokenTransition(transition.Duration, transition.Delay, transition.TimingFunction).GetHashCode())
            .ShouldBe((true, true));
        (transition == new TokenTransition(new TokenDuration(1, TokenDurationUnit.Seconds), transition.Delay, transition.TimingFunction),
                transition == new TokenTransition(transition.Duration, new TokenDuration(1, TokenDurationUnit.Milliseconds), transition.TimingFunction),
                transition == new TokenTransition(transition.Duration, transition.Delay, new TokenCubicBezier(0.42, 0, 1, 1)))
            .ShouldBe((false, false, false));
    }

    [Fact]
    public void ToString_gives_duration_delay_and_curve()
    {
        new TokenTransition(new TokenDuration(200, TokenDurationUnit.Milliseconds), new TokenDuration(0, TokenDurationUnit.Milliseconds), new TokenCubicBezier(0.5, 0, 1, 1))
            .ToString().ShouldBe("200ms 0ms [0.5, 0, 1, 1]");
    }

    private static string Transition(string duration, string delay, string timingFunction) =>
        "{\"duration\": " + duration + ", \"delay\": " + delay + ", \"timingFunction\": " + timingFunction + "}";

    private static string Parse(string json, out TokenTransition transition) =>
        TokenValueParsers.TryParseTransition(RawValues.InFile(json, "transition"), out transition, out var error, out _) + " " + error;
}

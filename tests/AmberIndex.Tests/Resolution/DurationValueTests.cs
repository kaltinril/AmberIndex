using System;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>duration</c> type (spec 8.5): an object with a numeric <c>value</c> and a <c>unit</c> of <c>ms</c> or
/// <c>s</c>, parsed by <see cref="TokenValueParsers.TryParseDuration"/>.
/// </summary>
public sealed class DurationValueTests
{
    [Theory]
    [InlineData("{\"value\": 300, \"unit\": \"ms\"}", 300d, TokenDurationUnit.Milliseconds)]
    [InlineData("{\"value\": 1.5, \"unit\": \"s\"}", 1.5d, TokenDurationUnit.Seconds)]
    [InlineData("{\"unit\": \"s\", \"value\": 2.5}", 2.5d, TokenDurationUnit.Seconds)]
    [InlineData("{\"value\": 0, \"unit\": \"ms\"}", 0d, TokenDurationUnit.Milliseconds)]
    [InlineData("{\"value\": -200, \"unit\": \"ms\"}", -200d, TokenDurationUnit.Milliseconds)]
    public void Duration_object_parses_to_value_and_unit(string json, double value, TokenDurationUnit unit)
    {
        var ok = TokenValueParsers.TryParseDuration(RawValues.InFile(json, "duration"), out var duration, out var error);

        (ok, error).ShouldBe((true, ValueParseError.None));
        (duration.Value, duration.Unit).ShouldBe((value, unit));
    }

    [Theory]
    [InlineData("{\"value\": 200}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"unit\": \"ms\"}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"value\": \"200\", \"unit\": \"ms\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": 200, \"unit\": true}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("200", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[200]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"value\": 1, \"unit\": \"min\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"value\": 1, \"unit\": \"MS\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"value\": \"{numbers.number}\", \"unit\": \"ms\"}", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("{\"value\": 1e400, \"unit\": \"s\"}", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("\"{motion.fast}\"", nameof(ValueParseError.UnresolvedReference))]
    public void Invalid_duration_is_rejected_with_the_reason(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseDuration(RawValues.InFile(json, "duration"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void Spec_8_5_DurationWithMinutesUnitIsReported()
    {
        TokenValueParsers.TryParseDuration(RawValues.InFile("{\"value\": 1, \"unit\": \"min\"}", "duration"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.UnknownUnit);
    }

    [Theory]
    [InlineData("\"200ms\"", 200d, TokenDurationUnit.Milliseconds)]
    [InlineData("\"0.5s\"", 0.5d, TokenDurationUnit.Seconds)]
    public void Legacy_string_duration_parses_with_a_warning(string json, double value, TokenDurationUnit unit)
    {
        var ok = TokenValueParsers.TryParseDuration(RawValues.InFile(json, "duration"), out var duration, out var error);

        (ok, error).ShouldBe((true, ValueParseError.LegacyStringForm));
        (duration.Value, duration.Unit).ShouldBe((value, unit));
    }

    [Theory]
    [InlineData("\"200\"")]
    [InlineData("\"2min\"")]
    [InlineData("\"ms\"")]
    public void String_that_is_not_the_legacy_form_is_the_wrong_kind(string json)
    {
        TokenValueParsers.TryParseDuration(RawValues.InFile(json, "duration"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.WrongJsonKind);
    }

    [Theory]
    [InlineData(300d, TokenDurationUnit.Milliseconds, 3_000_000L)]
    [InlineData(1.5d, TokenDurationUnit.Seconds, 15_000_000L)]
    [InlineData(2.5d, TokenDurationUnit.Seconds, 25_000_000L)]
    [InlineData(0d, TokenDurationUnit.Milliseconds, 0L)]
    [InlineData(-200d, TokenDurationUnit.Milliseconds, -2_000_000L)]
    [InlineData(0.0001d, TokenDurationUnit.Milliseconds, 1L)]
    public void ToTimeSpan_converts_to_the_nearest_tick(double value, TokenDurationUnit unit, long ticks)
    {
        new TokenDuration(value, unit).ToTimeSpan().Ticks.ShouldBe(ticks);
    }

    [Theory]
    [InlineData(0.00005d, 0L)]
    [InlineData(0.00025d, 2L)]
    [InlineData(0.00035d, 4L)]
    [InlineData(-0.00025d, -2L)]
    public void ToTimeSpan_rounds_an_exact_tie_to_the_even_tick(double milliseconds, long ticks)
    {
        // Each product with 10,000 is exactly a half tick in binary (0.5, 2.5, 3.5).
        new TokenDuration(milliseconds, TokenDurationUnit.Milliseconds).ToTimeSpan().Ticks.ShouldBe(ticks);
    }

    [Fact]
    public void ToTimeSpan_accepts_the_largest_tick_count_below_the_limit()
    {
        // 922337203685477.5 ms is 2^63 - 1024 ticks, the largest double below 2^63.
        new TokenDuration(922337203685477.5, TokenDurationUnit.Milliseconds).ToTimeSpan().Ticks.ShouldBe(9223372036854774784L);
    }

    [Fact]
    public void ToTimeSpan_reaches_TimeSpan_MinValue_and_throws_one_step_past_MaxValue()
    {
        // TimeSpan.MinValue is -2^63 ticks exactly; +2^63 ticks is one past TimeSpan.MaxValue.
        new TokenDuration(-922337203685477.5808, TokenDurationUnit.Milliseconds).ToTimeSpan().ShouldBe(TimeSpan.MinValue);
        Should.Throw<OverflowException>(() => new TokenDuration(922337203685477.5808, TokenDurationUnit.Milliseconds).ToTimeSpan());
    }

    [Fact]
    public void Legacy_string_with_a_number_beyond_double_is_out_of_range()
    {
        TokenValueParsers.TryParseDuration(RawValues.InFile("\"1e400ms\"", "duration"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.NumberOutOfRange);
    }

    [Fact]
    public void ToTimeSpan_keeps_fractional_milliseconds_on_every_target()
    {
        // .NET Framework's TimeSpan.FromMilliseconds rounds to whole milliseconds (1.5 gives 2); net10.0 does not.
        new TokenDuration(1.5, TokenDurationUnit.Milliseconds).ToTimeSpan().Ticks.ShouldBe(15_000L);
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(-1e300)]
    [InlineData(1e15)]
    public void ToTimeSpan_throws_when_the_duration_is_beyond_TimeSpan(double seconds)
    {
        Should.Throw<OverflowException>(() => new TokenDuration(seconds, TokenDurationUnit.Seconds).ToTimeSpan());
    }

    [Theory]
    [InlineData(200d, TokenDurationUnit.Milliseconds, "200ms")]
    [InlineData(0.5d, TokenDurationUnit.Seconds, "0.5s")]
    public void ToString_writes_the_shortest_number_and_the_unit(double value, TokenDurationUnit unit, string expected)
    {
        new TokenDuration(value, unit).ToString().ShouldBe(expected);
    }

    [Fact]
    public void Equality_compares_value_and_unit_as_written()
    {
        var ms = new TokenDuration(1000, TokenDurationUnit.Milliseconds);

        (ms == new TokenDuration(1000, TokenDurationUnit.Milliseconds), ms == new TokenDuration(1, TokenDurationUnit.Seconds), ms.GetHashCode() == new TokenDuration(1000, TokenDurationUnit.Milliseconds).GetHashCode())
            .ShouldBe((true, false, true));
    }

    [Fact]
    public void Constructor_rejects_a_value_JSON_cannot_hold_and_an_undefined_unit()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenDuration(double.NaN, TokenDurationUnit.Seconds)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenDuration(1, (TokenDurationUnit)9)).ParamName.ShouldBe("unit");
    }
}

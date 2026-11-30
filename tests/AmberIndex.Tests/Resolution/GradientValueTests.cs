using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>gradient</c> type (spec 9.7): a non-empty array of stops, each a <c>color</c> and a <c>position</c> clamped
/// to [0, 1], parsed by <see cref="TokenValueParsers.TryParseGradient"/>.
/// </summary>
public sealed class GradientValueTests
{
    private const string Black = "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}";

    [Fact]
    public void Spec_example_55_blue_to_red_parses()
    {
        const string json = """
            [
              {
                "color": {
                  "colorSpace": "srgb",
                  "components": [0, 0, 1]
                },
                "position": 0
              },
              {
                "color": {
                  "colorSpace": "srgb",
                  "components": [1, 0, 0]
                },
                "position": 1
              }
            ]
            """;

        Parse(json, out var gradient).ShouldBe("True None");

        gradient.Stops.ShouldBe([
            new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 0, 0, 1), 0),
            new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0), 1),
        ]);
    }

    [Fact]
    public void Spec_example_56_stop_positions_are_kept_in_file_order()
    {
        Parse("[" + Stop(Black, "0.666") + ", " + Stop(Black, "1") + "]", out var gradient).ShouldBe("True None");

        gradient.Stops.Select(stop => stop.Position).ShouldBe([0.666, 1d]);
    }

    [Fact]
    public void Stops_are_not_sorted()
    {
        Parse("[" + Stop(Black, "1") + ", " + Stop(Black, "0") + "]", out var gradient).ShouldBe("True None");

        gradient.Stops.Select(stop => stop.Position).ShouldBe([1d, 0d]);
    }

    [Fact]
    public void Spec_9_7_GradientPositionIsClamped()
    {
        Parse("[" + Stop(Black, "42") + ", " + Stop(Black, "-99") + ", " + Stop(Black, "0.5") + "]", out var gradient).ShouldBe("True None");

        gradient.Stops.Select(stop => stop.Position).ShouldBe([1d, 0d, 0.5]);
    }

    [Fact]
    public void Clamped_position_equals_the_bound_it_clamps_to()
    {
        Parse("[" + Stop(Black, "42") + "]", out var outside).ShouldBe("True None");
        Parse("[" + Stop(Black, "1") + "]", out var bound).ShouldBe("True None");

        (outside == bound, outside.GetHashCode() == bound.GetHashCode()).ShouldBe((true, true));
    }

    [Fact]
    public void Single_stop_parses()
    {
        Parse("[" + Stop(Black, "0.5") + "]", out var gradient).ShouldBe("True None");

        gradient.Stops.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("[]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"color\": " + Black + ", \"position\": 0}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"linear-gradient(red, blue)\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[{\"position\": 0}]", nameof(ValueParseError.MissingProperty))]
    [InlineData("[{\"color\": " + Black + "}]", nameof(ValueParseError.MissingProperty))]
    [InlineData("[{\"color\": " + Black + ", \"position\": \"0\"}]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[{\"color\": " + Black + ", \"position\": {\"value\": 0, \"unit\": \"px\"}}]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[{\"color\": " + Black + ", \"position\": 1e400}]", nameof(ValueParseError.NumberOutOfRange))]
    [InlineData("[{\"color\": 0, \"position\": 0}]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[0.5]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[\"red\"]", nameof(ValueParseError.WrongJsonKind))]
    public void Invalid_gradient_is_rejected_with_the_reason(string json, string expected)
    {
        Parse(json, out _).ShouldBe("False " + expected);
    }

    [Fact]
    public void Color_is_checked_before_position()
    {
        Parse("[{\"position\": \"0\"}]", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_7_GradientObjectValueIsReported()
    {
        Parse(Stop(Black, "0"), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_7_GradientStopMissingPositionIsReported()
    {
        Parse("[{\"color\": " + Black + "}, " + Stop(Black, "1") + "]", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_7_GradientStopColorNumberIsReported()
    {
        Parse("[" + Stop("1", "0") + "]", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_7_GradientStopPositionDimensionIsReported()
    {
        Parse("[" + Stop(Black, "{\"value\": 1, \"unit\": \"px\"}") + "]", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_2_CompositeWithExtraSubValueIsReported()
    {
        Parse("[{\"color\": " + Black + ", \"position\": 0, \"midpoint\": 0.5}]", out _).ShouldBe("True UnknownMember");
    }

    [Fact]
    public void Stop_constructor_rejects_positions_outside_the_unit_range()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenGradientStop(default, 1.5)).ParamName.ShouldBe("position");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenGradientStop(default, -0.1)).ParamName.ShouldBe("position");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenGradientStop(default, double.NaN)).ParamName.ShouldBe("position");
    }

    [Fact]
    public void Gradient_constructor_copies_its_input_and_rejects_null_and_empty()
    {
        var stops = new[] { new TokenGradientStop(default, 0) };
        var gradient = new TokenGradient(stops);

        stops[0] = new TokenGradientStop(default, 1);

        gradient.Stops[0].Position.ShouldBe(0);
        Should.Throw<NotSupportedException>(() => ((IList<TokenGradientStop>)gradient.Stops)[0] = default);
        Should.Throw<ArgumentNullException>(() => new TokenGradient(null!)).ParamName.ShouldBe("stops");
        Should.Throw<ArgumentException>(() => new TokenGradient(Array.Empty<TokenGradientStop>())).ParamName.ShouldBe("stops");
    }

    [Fact]
    public void Enumerable_constructor_copies_its_input_and_rejects_null_and_empty()
    {
        var stops = new List<TokenGradientStop> { new(default, 0) };
        var gradient = new TokenGradient(stops);

        stops.Add(new TokenGradientStop(default, 1));

        gradient.Stops.Count.ShouldBe(1);
        Should.Throw<ArgumentNullException>(() => new TokenGradient((IEnumerable<TokenGradientStop>)null!)).ParamName.ShouldBe("stops");
        Should.Throw<ArgumentException>(() => new TokenGradient(new List<TokenGradientStop>())).ParamName.ShouldBe("stops");
    }

    [Fact]
    public void Equality_compares_every_stop_in_order()
    {
        var a = new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 0, 0, 1), 0);
        var b = new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0), 1);

        (new TokenGradient(a, b) == new TokenGradient(a, b), new TokenGradient(a, b).GetHashCode() == new TokenGradient(a, b).GetHashCode(), a == new TokenGradientStop(a.Color, -0d))
            .ShouldBe((true, true, true));
        (new TokenGradient(a, b) == new TokenGradient(b, a), new TokenGradient(a, b) == new TokenGradient(a), a == new TokenGradientStop(a.Color, 0.5))
            .ShouldBe((false, false, false));
    }

    [Fact]
    public void Default_has_no_stops()
    {
        default(TokenGradient).Stops.ShouldBeEmpty();
    }

    [Fact]
    public void ToString_lists_each_stop()
    {
        new TokenGradient(new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 0, 0, 1), 0), new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0), 1))
            .ToString().ShouldBe("srgb(0 0 1) 0, srgb(1 0 0) 1");
    }

    private static string Stop(string color, string position) => "{\"color\": " + color + ", \"position\": " + position + "}";

    private static string Parse(string json, out TokenGradient gradient) =>
        TokenValueParsers.TryParseGradient(RawValues.InFile(json, "gradient"), out gradient, out var error, out _) + " " + error;
}

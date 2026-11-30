using System;
using System.Linq;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Two rules every value parser shares. A <c>$ref</c> left to substitute ranks below every other failure, because a
/// substitution cannot repair another member, an array length or a range. And only an object whose one member is a
/// string <c>$ref</c> is a reference (object model section 3, ReferenceSite); <c>$ref</c> beside other members, or
/// with a value that is not a string, is ordinary content.
/// </summary>
public sealed class ReferencePrecedenceTests
{
    private const string Black = "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}";
    private const string Px0 = "{\"value\": 0, \"unit\": \"px\"}";
    private const string Ms0 = "{\"value\": 0, \"unit\": \"ms\"}";

    [Theory]
    [InlineData("dimension", "{\"value\": {\"$ref\": \"#/a\"}, \"unit\": 5}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("dimension", "{\"value\": {\"$ref\": \"#/a\"}, \"unit\": \"furlong\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("duration", "{\"value\": {\"$ref\": \"#/a\"}}", nameof(ValueParseError.MissingProperty))]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 0]}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 5, 0]}", nameof(ValueParseError.OutOfRange))]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 0, 0], \"alpha\": \"bad\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("color", "{\"colorSpace\": \"bogus\", \"components\": [{\"$ref\": \"#/x\"}, 0, 0]}", nameof(ValueParseError.UnknownColorSpace))]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0], \"alpha\": 2, \"hex\": {\"$ref\": \"#/h\"}}", nameof(ValueParseError.OutOfRange))]
    [InlineData("cubicBezier", "[0.5, 0, 1, {\"$ref\": \"#/x\"}, 7]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("cubicBezier", "[{\"$ref\": \"#/x\"}, 0, 2, 1]", nameof(ValueParseError.OutOfRange))]
    [InlineData("fontFamily", "[{\"$ref\": \"#/x\"}, 12]", nameof(ValueParseError.WrongJsonKind))]
    public void Single_value_failure_outranks_a_ref_left_to_substitute(string type, string json, string expected)
    {
        Parse(type, json).ShouldBe("False " + expected);
    }

    [Theory]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/c\"}}")]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 0, 0]}")]
    [InlineData("cubicBezier", "[{\"$ref\": \"#/x\"}, 0, 1, 1]")]
    [InlineData("dimension", "{\"value\": {\"$ref\": \"#/a\"}, \"unit\": \"px\"}")]
    public void Ref_is_reported_when_nothing_else_is_wrong(string type, string json)
    {
        Parse(type, json).ShouldBe("False UnresolvedReference");
    }

    [Theory]
    [InlineData("{\"color\": " + Black + ", \"width\": {\"value\": {\"$ref\": \"#/a\"}, \"unit\": 5}, \"style\": \"solid\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": " + Black + ", \"width\": {\"value\": {\"$ref\": \"#/a\"}, \"unit\": \"furlong\"}, \"style\": \"solid\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"color\": {\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 0]}, \"width\": " + Px0 + ", \"style\": \"solid\"}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"color\": {\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 5, 0]}, \"width\": " + Px0 + ", \"style\": \"solid\"}", nameof(ValueParseError.OutOfRange))]
    [InlineData("{\"color\": {\"colorSpace\": \"srgb\", \"components\": [{\"$ref\": \"#/x\"}, 0, 0], \"alpha\": \"bad\"}, \"width\": " + Px0 + ", \"style\": \"solid\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": {\"colorSpace\": \"bogus\", \"components\": [{\"$ref\": \"#/x\"}, 0, 0]}, \"width\": " + Px0 + ", \"style\": \"solid\"}", nameof(ValueParseError.UnknownColorSpace))]
    public void Border_failure_outranks_a_ref_inside_a_sub_value(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseBorder(RawValues.InFile(json, "border"), out _, out var error, out var references);

        (ok, error.ToString(), references.Count).ShouldBe((false, expected, 0));
    }

    [Fact]
    public void Transition_timing_function_length_outranks_a_ref_element()
    {
        var json = "{\"duration\": " + Ms0 + ", \"delay\": " + Ms0 + ", \"timingFunction\": [0.5, 0, 1, {\"$ref\": \"#/x\"}, 7]}";

        var ok = TokenValueParsers.TryParseTransition(RawValues.InFile(json, "transition"), out _, out var error, out var references);

        (ok, error, references.Count).ShouldBe((false, ValueParseError.WrongArrayLength, 0));
    }

    [Theory]
    [InlineData("dimension", "{\"$ref\": \"#/a\", \"value\": 4, \"unit\": \"px\"}", "True None")]
    [InlineData("dimension", "{\"$ref\": \"#/a\", \"unit\": \"px\"}", "False MissingProperty")]
    [InlineData("dimension", "{\"$ref\": 5}", "False MissingProperty")]
    [InlineData("duration", "{\"$ref\": [\"#/a\"]}", "False MissingProperty")]
    [InlineData("color", "{\"$ref\": \"#/c\", \"colorSpace\": \"srgb\"}", "False MissingProperty")]
    [InlineData("color", "{\"$ref\": true}", "False MissingProperty")]
    [InlineData("fontWeight", "{\"$ref\": \"#/w\", \"x\": 1}", "False WrongJsonKind")]
    [InlineData("fontFamily", "{\"$ref\": 1}", "False WrongJsonKind")]
    [InlineData("cubicBezier", "[{\"$ref\": \"#/n\", \"x\": 1}, 0, 1, 1]", "False WrongJsonKind")]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": {\"$ref\": \"#/c\", \"x\": 1}}", "False WrongJsonKind")]
    public void Ref_with_siblings_or_a_non_string_ref_is_not_a_reference_in_a_single_value(string type, string json, string expected)
    {
        Parse(type, json).ShouldBe(expected);
    }

    [Theory]
    [InlineData("border", "{\"$ref\": \"#/border/heavy/$value\", \"color\": 1}", "False WrongJsonKind")]
    [InlineData("strokeStyle", "{\"$ref\": 5}", "False MissingProperty")]
    [InlineData("strokeStyle", "{\"dashArray\": {\"$ref\": \"#/d\", \"x\": 1}, \"lineCap\": \"round\"}", "False WrongJsonKind")]
    [InlineData("shadow", "[{\"$ref\": \"#/s\", \"color\": " + Black + "}]", "False MissingProperty")]
    [InlineData("gradient", "[{\"$ref\": \"#/g\", \"color\": " + Black + ", \"position\": 0}]", "True UnknownMember")]
    [InlineData("typography", "{\"$ref\": null}", "False MissingProperty")]
    public void Ref_with_siblings_or_a_non_string_ref_is_not_a_reference_in_a_composite(string type, string json, string expected)
    {
        var (result, references) = ParseComposite(type, json);

        (result, references).ShouldBe((expected, 0));
    }

    private static string Parse(string type, string json)
    {
        var raw = RawValues.InFile(json, type);
        ValueParseError error;
        var ok = type switch
        {
            "dimension" => TokenValueParsers.TryParseDimension(raw, out _, out error),
            "duration" => TokenValueParsers.TryParseDuration(raw, out _, out error),
            "color" => TokenValueParsers.TryParseColor(raw, out _, out error),
            "fontWeight" => TokenValueParsers.TryParseFontWeight(raw, out _, out error),
            "fontFamily" => TokenValueParsers.TryParseFontFamily(raw, out _, out error),
            "cubicBezier" => TokenValueParsers.TryParseCubicBezier(raw, out _, out error),
            _ => throw new ArgumentException($"'{type}' is not a single-value type.", nameof(type)),
        };
        return ok + " " + error;
    }

    private static (string Result, int References) ParseComposite(string type, string json)
    {
        var raw = RawValues.InFile(json, type);
        ValueParseError error;
        System.Collections.Generic.IReadOnlyList<ValueReference> references;
        var ok = type switch
        {
            "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(raw, out _, out error, out references),
            "border" => TokenValueParsers.TryParseBorder(raw, out _, out error, out references),
            "shadow" => TokenValueParsers.TryParseShadow(raw, out _, out error, out references),
            "gradient" => TokenValueParsers.TryParseGradient(raw, out _, out error, out references),
            "typography" => TokenValueParsers.TryParseTypography(raw, out _, out error, out references),
            _ => throw new ArgumentException($"'{type}' is not a composite type here.", nameof(type)),
        };
        return (ok + " " + error, references.Count);
    }
}

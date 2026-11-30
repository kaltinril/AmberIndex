using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Conformance;

/// <summary>
/// Runs the vendored DTCG Format Module 2025.10 suite, driven by its manifest, through the single-value type parsers
/// (spec 8.1 to 8.6). The suite only says valid or invalid, so each negative fixture's expected reason is recorded
/// here (conformance matrix, "Assert the reason, not just the verdict"). Values are parsed straight from the raw
/// text; references are not resolved here, which is the resolver's job.
/// </summary>
public sealed class SingleValueTypeSuiteTests
{
    private const string FormatFolder = VendoredFixtures.DtcgTestSuiteFolder + "tests/2025.10/format/";

    private static readonly string[] TypeFolders = ["colors", "cubicBezier", "dimensions", "durations", "fontFamily", "fontWeight"];

    // Every negative fixture the conformance matrix assigns to Phase 10 that a single-value parser can judge alone:
    // the six type folders and the four curly-brace-in-subvalue references (matrix A18). The three hex fixtures parse
    // with the InvalidHex warning, a Violation, so they are invalid under Strict as the suite expects.
    private static readonly Dictionary<string, (string Path, string Error)> ExpectedNegatives = new(StringComparer.Ordinal)
    {
        ["negative/colors/color-alpha-out-of-range.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-component-out-of-range.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-components-not-array.json"] = ("invalid-color", nameof(ValueParseError.WrongJsonKind)),
        ["negative/colors/color-hex-not-string.json"] = ("invalid-color", nameof(ValueParseError.InvalidHex)),
        ["negative/colors/color-hex-with-alpha.json"] = ("invalid-color", nameof(ValueParseError.InvalidHex)),
        ["negative/colors/color-hex-wrong-format.json"] = ("invalid-color", nameof(ValueParseError.InvalidHex)),
        ["negative/colors/color-hsl-hue-equals-360.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-hsl-negative-lightness.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-hsl-saturation-over-100.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-lab-lightness-over-100.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-lch-negative-chroma.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-missing-colorSpace.json"] = ("invalid-color", nameof(ValueParseError.MissingProperty)),
        ["negative/colors/color-missing-components.json"] = ("invalid-color", nameof(ValueParseError.MissingProperty)),
        ["negative/colors/color-mixed-none-and-invalid.json"] = ("invalid-color", nameof(ValueParseError.InvalidKeyword)),
        ["negative/colors/color-negative-alpha.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-negative-component.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-oklab-lightness-over-1.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-oklch-hue-equals-360.json"] = ("invalid-color", nameof(ValueParseError.OutOfRange)),
        ["negative/colors/color-unknown-colorSpace.json"] = ("invalid-color", nameof(ValueParseError.UnknownColorSpace)),
        ["negative/colors/color-wrong-component-count.json"] = ("invalid-color", nameof(ValueParseError.WrongArrayLength)),
        ["negative/cubicBezier/cubicBezier-negative-x.json"] = ("invalid-cubicBezier", nameof(ValueParseError.OutOfRange)),
        ["negative/cubicBezier/cubicBezier-string-value.json"] = ("invalid-cubicBezier", nameof(ValueParseError.WrongJsonKind)),
        ["negative/cubicBezier/cubicBezier-wrong-length.json"] = ("invalid-cubicBezier", nameof(ValueParseError.WrongArrayLength)),
        ["negative/cubicBezier/cubicBezier-x-out-of-range.json"] = ("invalid-cubicBezier", nameof(ValueParseError.OutOfRange)),
        ["negative/dimensions/dimension-missing-unit.json"] = ("invalid-dimension", nameof(ValueParseError.MissingProperty)),
        ["negative/dimensions/dimension-missing-value.json"] = ("invalid-dimension", nameof(ValueParseError.MissingProperty)),
        ["negative/dimensions/dimension-string-value.json"] = ("invalid-dimension", nameof(ValueParseError.WrongJsonKind)),
        ["negative/dimensions/dimension-wrong-unit.json"] = ("invalid-dimension", nameof(ValueParseError.UnknownUnit)),
        ["negative/durations/duration-missing-unit.json"] = ("invalid-duration", nameof(ValueParseError.MissingProperty)),
        ["negative/durations/duration-missing-value.json"] = ("invalid-duration", nameof(ValueParseError.MissingProperty)),
        ["negative/durations/duration-wrong-unit.json"] = ("invalid-duration", nameof(ValueParseError.UnknownUnit)),
        ["negative/fontFamily/fontFamily-array-with-number.json"] = ("invalid-fontFamily", nameof(ValueParseError.WrongJsonKind)),
        ["negative/fontFamily/fontFamily-number.json"] = ("invalid-fontFamily", nameof(ValueParseError.WrongJsonKind)),
        ["negative/fontWeight/fontWeight-out-of-range-high.json"] = ("invalid-fontWeight", nameof(ValueParseError.OutOfRange)),
        ["negative/fontWeight/fontWeight-out-of-range-low.json"] = ("invalid-fontWeight", nameof(ValueParseError.OutOfRange)),
        ["negative/fontWeight/fontWeight-unknown-string.json"] = ("invalid-fontWeight", nameof(ValueParseError.InvalidKeyword)),
        ["negative/fontWeight/fontWeight-wrong-case.json"] = ("invalid-fontWeight", nameof(ValueParseError.InvalidKeyword)),
        ["negative/references/color-curly-brace-in-subvalue.json"] = ("invalid-color", nameof(ValueParseError.ReferenceNotAllowed)),
        ["negative/references/cubicBezier-curly-brace-in-subvalue.json"] = ("invalid-cubicBezier", nameof(ValueParseError.ReferenceNotAllowed)),
        ["negative/references/dimension-curly-brace-in-subvalue.json"] = ("invalid-dimension", nameof(ValueParseError.ReferenceNotAllowed)),
        ["negative/references/duration-curly-brace-in-subvalue.json"] = ("invalid-duration", nameof(ValueParseError.ReferenceNotAllowed)),
    };

    private static readonly IReadOnlyList<(string Input, bool Positive)> Manifest = LoadManifest();

    public static TheoryData<string> TypeFolderPositives { get; } =
        new(Manifest.Where(test => test.Positive && InTypeFolder(test.Input)).Select(test => test.Input));

    public static TheoryData<string> AllPositives { get; } = new(Manifest.Where(test => test.Positive).Select(test => test.Input));

    public static TheoryData<string> ExpectedNegativeInputs { get; } = new(ExpectedNegatives.Keys);

    [Theory]
    [MemberData(nameof(TypeFolderPositives))]
    public void Positive_fixture_of_a_single_value_type_parses(string input)
    {
        var values = SingleValueTokens(input);

        values.ShouldNotBeEmpty();
        values.Select(value => (value.Path, Parse(value))).ShouldBe(values.Select(value => (value.Path, Parsed)));
    }

    [Theory]
    [MemberData(nameof(AllPositives))]
    public void Single_value_token_in_any_positive_fixture_parses_or_awaits_the_resolver(string input)
    {
        // Positive fixtures in other folders hold aliases and $ref objects that only the resolver can substitute.
        foreach (var value in SingleValueTokens(input))
        {
            Parse(value).ShouldBeOneOf(Parsed, nameof(ValueParseError.UnresolvedReference));
        }
    }

    [Theory]
    [MemberData(nameof(ExpectedNegativeInputs))]
    public void Negative_fixture_is_rejected_for_the_recorded_reason(string input)
    {
        var failures = SingleValueTokens(input)
            .Select(value => (value.Path, Error: Parse(value)))
            .Where(result => result.Error != Parsed)
            .ToArray();

        failures.ShouldBe([ExpectedNegatives[input]]);
    }

    [Fact]
    public void Every_negative_fixture_of_the_six_type_folders_has_a_recorded_reason()
    {
        var negatives = Manifest.Where(test => !test.Positive && InTypeFolder(test.Input)).Select(test => test.Input);

        negatives.ShouldBe(ExpectedNegatives.Keys.Where(InTypeFolder), ignoreOrder: true);
    }

    [Fact]
    public void Every_recorded_negative_is_a_negative_test_in_the_manifest()
    {
        var negatives = Manifest.Where(test => !test.Positive).Select(test => test.Input).ToHashSet(StringComparer.Ordinal);

        ExpectedNegatives.Keys.Where(input => !negatives.Contains(input)).ShouldBeEmpty();
    }

    // A successful parse with no warning; any other outcome is the error's name.
    private const string Parsed = "Parsed";

    private static string Parse(FixtureValue value)
    {
        ValueParseError error;
        var ok = value.Type switch
        {
            "dimension" => TokenValueParsers.TryParseDimension(value.Raw, out _, out error),
            "duration" => TokenValueParsers.TryParseDuration(value.Raw, out _, out error),
            "color" => TokenValueParsers.TryParseColor(value.Raw, out _, out error),
            "fontWeight" => TokenValueParsers.TryParseFontWeight(value.Raw, out _, out error),
            "fontFamily" => TokenValueParsers.TryParseFontFamily(value.Raw, out _, out error),
            "cubicBezier" => TokenValueParsers.TryParseCubicBezier(value.Raw, out _, out error),
            _ => throw new ArgumentException($"'{value.Type}' is not a single-value type.", nameof(value)),
        };
        return ok && error == ValueParseError.None ? Parsed : error.ToString();
    }

    private static List<FixtureValue> SingleValueTokens(string input) =>
        RawValues.FromFixture(FormatFolder + input).Where(value => value.Type is "dimension" or "duration" or "color" or "fontWeight" or "fontFamily" or "cubicBezier").ToList();

    private static bool InTypeFolder(string input) =>
        TypeFolders.Any(folder => input.StartsWith("positive/" + folder + "/", StringComparison.Ordinal) || input.StartsWith("negative/" + folder + "/", StringComparison.Ordinal));

    private static List<(string Input, bool Positive)> LoadManifest()
    {
        using var document = JsonDocument.Parse(Fixture.ReadBytes(FormatFolder + "manifest.json"));
        var tests = new List<(string, bool)>();
        foreach (var test in document.RootElement.GetProperty("tests").EnumerateArray())
        {
            var kind = test.GetProperty("type").GetString();
            var positive = kind switch
            {
                "PositiveEvaluationTest" => true,
                "NegativeEvaluationTest" => false,
                _ => throw new InvalidOperationException($"Unknown manifest test type '{kind}'."),
            };
            tests.Add((test.GetProperty("input").GetString()!, positive));
        }

        return tests;
    }
}

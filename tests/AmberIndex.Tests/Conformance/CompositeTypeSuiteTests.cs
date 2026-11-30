using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Conformance;

/// <summary>
/// Runs the vendored DTCG Format Module 2025.10 suite, driven by its manifest, through the composite type parsers
/// (spec 9.3 to 9.8). As in <see cref="SingleValueTypeSuiteTests"/>, each negative fixture's expected reason is
/// recorded here. References are not resolved: a negative that only the resolver can judge is recorded with the
/// sub-value the parser hands it.
/// </summary>
public sealed class CompositeTypeSuiteTests
{
    private const string Parsed = "Parsed";

    private static readonly string[] TypeFolders = ["borders", "gradients", "shadows", "strokeStyles", "transitions", "typography"];

    // Every negative fixture the conformance matrix assigns to F10.4 that a composite parser can judge alone: the six
    // type folders and composite-json-pointer-missing-required, whose $ref cannot supply the missing members.
    // border-wrong-color-type parses with the LegacyStringForm warning ("#ff0000", A27), a Violation, so it is invalid
    // under Strict as the suite expects.
    private static readonly Dictionary<string, (string Path, string Error)> ExpectedNegatives = new(StringComparer.Ordinal)
    {
        ["negative/borders/border-composite-color-wrong-type.json"] = ("invalid-border", nameof(ValueParseError.WrongJsonKind)),
        ["negative/borders/border-missing-color.json"] = ("invalid-border", nameof(ValueParseError.MissingProperty)),
        ["negative/borders/border-missing-style.json"] = ("invalid-border", nameof(ValueParseError.MissingProperty)),
        ["negative/borders/border-missing-width.json"] = ("invalid-border", nameof(ValueParseError.MissingProperty)),
        ["negative/borders/border-style-wrong-type.json"] = ("invalid-border", nameof(ValueParseError.WrongJsonKind)),
        ["negative/borders/border-wrong-color-type.json"] = ("invalid-border", nameof(ValueParseError.LegacyStringForm)),
        ["negative/gradients/gradient-empty-array.json"] = ("invalid-gradient", nameof(ValueParseError.WrongArrayLength)),
        ["negative/gradients/gradient-missing-color.json"] = ("invalid-gradient", nameof(ValueParseError.MissingProperty)),
        ["negative/gradients/gradient-missing-position.json"] = ("invalid-gradient", nameof(ValueParseError.MissingProperty)),
        ["negative/gradients/gradient-position-string.json"] = ("invalid-gradient", nameof(ValueParseError.WrongJsonKind)),
        ["negative/shadows/shadow-array-with-non-object.json"] = ("invalid-shadow", nameof(ValueParseError.WrongJsonKind)),
        ["negative/shadows/shadow-missing-blur.json"] = ("invalid-shadow", nameof(ValueParseError.MissingProperty)),
        ["negative/shadows/shadow-missing-color.json"] = ("invalid-shadow", nameof(ValueParseError.MissingProperty)),
        ["negative/shadows/shadow-missing-offsetX.json"] = ("invalid-shadow", nameof(ValueParseError.MissingProperty)),
        ["negative/shadows/shadow-missing-offsetY.json"] = ("invalid-shadow", nameof(ValueParseError.MissingProperty)),
        ["negative/shadows/shadow-missing-spread.json"] = ("invalid-shadow", nameof(ValueParseError.MissingProperty)),
        ["negative/shadows/shadow-wrong-inset-type.json"] = ("invalid-shadow", nameof(ValueParseError.WrongJsonKind)),
        ["negative/strokeStyles/strokeStyle-dashArray-non-dimension.json"] = ("invalid-strokeStyle", nameof(ValueParseError.WrongJsonKind)),
        ["negative/strokeStyles/strokeStyle-empty-dashArray.json"] = ("invalid-strokeStyle", nameof(ValueParseError.WrongArrayLength)),
        ["negative/strokeStyles/strokeStyle-missing-dashArray.json"] = ("invalid-strokeStyle", nameof(ValueParseError.MissingProperty)),
        ["negative/strokeStyles/strokeStyle-missing-lineCap.json"] = ("invalid-strokeStyle", nameof(ValueParseError.MissingProperty)),
        ["negative/strokeStyles/strokeStyle-unknown-string.json"] = ("invalid-strokeStyle", nameof(ValueParseError.InvalidKeyword)),
        ["negative/strokeStyles/strokeStyle-wrong-lineCap.json"] = ("invalid-strokeStyle", nameof(ValueParseError.InvalidKeyword)),
        ["negative/transitions/transition-missing-delay.json"] = ("invalid-transition", nameof(ValueParseError.MissingProperty)),
        ["negative/transitions/transition-missing-duration.json"] = ("invalid-transition", nameof(ValueParseError.MissingProperty)),
        ["negative/transitions/transition-missing-timingFunction.json"] = ("invalid-transition", nameof(ValueParseError.MissingProperty)),
        ["negative/typography/typography-composite-dimension-wrong-type.json"] = ("invalid-typography", nameof(ValueParseError.WrongJsonKind)),
        ["negative/typography/typography-lineHeight-wrong-type.json"] = ("invalid-typography", nameof(ValueParseError.WrongJsonKind)),
        ["negative/typography/typography-missing-fontFamily.json"] = ("invalid-typography", nameof(ValueParseError.MissingProperty)),
        ["negative/typography/typography-missing-fontSize.json"] = ("invalid-typography", nameof(ValueParseError.MissingProperty)),
        ["negative/typography/typography-missing-fontWeight.json"] = ("invalid-typography", nameof(ValueParseError.MissingProperty)),
        ["negative/typography/typography-missing-letterSpacing.json"] = ("invalid-typography", nameof(ValueParseError.MissingProperty)),
        ["negative/typography/typography-missing-lineHeight.json"] = ("invalid-typography", nameof(ValueParseError.MissingProperty)),
        ["negative/references/composite-json-pointer-missing-required.json"] = ("invalid-shadow", nameof(ValueParseError.MissingProperty)),
    };

    // The F10.4 reference negatives the parser cannot judge alone: each $ref points at a value of the wrong type, which
    // only the resolver sees. The parser must hand over exactly the sub-value that holds it.
    private static readonly Dictionary<string, (string Path, string Pointer, string? Type)> ResolverNegatives = new(StringComparer.Ordinal)
    {
        ["negative/references/composite-ref-to-number-for-dimension.json"] = ("invalid-border", "/width", "dimension"),
        ["negative/references/composite-ref-to-partial-color.json"] = ("invalid-shadow", "/color", "color"),
        ["negative/references/composite-ref-wrong-subvalue-type.json"] = ("invalid-shadow", "/color", "color"),
        ["negative/references/gradient-ref-to-non-gradient-stop.json"] = ("invalid-gradient", "/0", "gradient"),
        ["negative/references/stroke-dashArray-ref-wrong-type.json"] = ("invalid-strokeStyle", "/dashArray/0", "dimension"),
    };

    private static readonly IReadOnlyList<(string Input, bool Positive)> Manifest = DtcgFormatSuite.Manifest;

    public static TheoryData<string> TypeFolderPositives { get; } =
        new(Manifest.Where(test => test.Positive && InTypeFolder(test.Input)).Select(test => test.Input));

    public static TheoryData<string> AllPositives { get; } = new(Manifest.Where(test => test.Positive).Select(test => test.Input));

    public static TheoryData<string> ExpectedNegativeInputs { get; } = new(ExpectedNegatives.Keys);

    public static TheoryData<string> ResolverNegativeInputs { get; } = new(ResolverNegatives.Keys);

    [Theory]
    [MemberData(nameof(TypeFolderPositives))]
    public void Positive_fixture_of_a_composite_type_parses(string input)
    {
        var values = CompositeTokens(input);

        values.ShouldNotBeEmpty();
        values.Select(value => (value.Path, Parse(value, out _))).ShouldBe(values.Select(value => (value.Path, Parsed)));
    }

    [Theory]
    [MemberData(nameof(AllPositives))]
    public void Composite_token_in_any_positive_fixture_parses_or_awaits_the_resolver(string input)
    {
        foreach (var value in CompositeTokens(input))
        {
            var error = Parse(value, out var references);
            error.ShouldBeOneOf(Parsed, nameof(ValueParseError.UnresolvedReference));
            if (error == Parsed)
            {
                references.ShouldBeEmpty();
                continue;
            }

            // Each span holds exactly a reference in its own syntax, or for IsReference false a sub-value holding a $ref.
            references.ShouldNotBeEmpty();
            var utf8 = value.Raw.Utf8.Span.ToArray();
            foreach (var reference in references)
            {
                var text = Encoding.UTF8.GetString(utf8, reference.Start, reference.Length);
                var curly = reference.Syntax == ValueReferenceSyntax.Curly;
                var wellFormed = curly
                    ? reference.IsReference && text.StartsWith("\"{", StringComparison.Ordinal) && text.EndsWith("}\"", StringComparison.Ordinal)
                    : text.StartsWith("{", StringComparison.Ordinal) && text.Contains("\"$ref\"");
                wellFormed.ShouldBeTrue(value.Path + " " + reference + ": " + text);
            }
        }
    }

    [Theory]
    [MemberData(nameof(ExpectedNegativeInputs))]
    public void Negative_fixture_is_rejected_for_the_recorded_reason(string input)
    {
        var failures = CompositeTokens(input)
            .Select(value => (value.Path, Error: Parse(value, out _)))
            .Where(result => result.Error != Parsed)
            .ToArray();

        failures.ShouldBe([ExpectedNegatives[input]]);
    }

    [Theory]
    [MemberData(nameof(ResolverNegativeInputs))]
    public void Negative_fixture_the_resolver_judges_hands_it_the_offending_sub_value(string input)
    {
        var failures = new List<(string Path, string Error, string Pointer, string? Type)>();
        foreach (var value in CompositeTokens(input))
        {
            var error = Parse(value, out var references);
            if (error != Parsed)
            {
                failures.AddRange(references.DefaultIfEmpty().Select(reference => (value.Path, error, reference.Pointer, reference.Type)));
            }
        }

        var (path, pointer, type) = ResolverNegatives[input];
        failures.ShouldBe([(path, nameof(ValueParseError.UnresolvedReference), pointer, type)]);
    }

    [Fact]
    public void Every_negative_fixture_of_the_six_type_folders_has_a_recorded_reason()
    {
        var negatives = Manifest.Where(test => !test.Positive && InTypeFolder(test.Input)).Select(test => test.Input);

        negatives.ShouldBe(ExpectedNegatives.Keys.Where(InTypeFolder), ignoreOrder: true);
    }

    [Fact]
    public void Every_reference_negative_with_a_failing_composite_token_is_recorded()
    {
        var recorded = ExpectedNegatives.Keys.Concat(ResolverNegatives.Keys).ToHashSet(StringComparer.Ordinal);
        var failing = Manifest
            .Where(test => !test.Positive && test.Input.StartsWith("negative/references/", StringComparison.Ordinal))
            .Where(test => CompositeTokens(test.Input).Any(value => Parse(value, out _) != Parsed))
            .Select(test => test.Input);

        failing.Where(input => !recorded.Contains(input)).ShouldBeEmpty();
    }

    [Fact]
    public void Every_recorded_negative_is_a_negative_test_in_the_manifest()
    {
        var negatives = Manifest.Where(test => !test.Positive).Select(test => test.Input).ToHashSet(StringComparer.Ordinal);

        ExpectedNegatives.Keys.Concat(ResolverNegatives.Keys).Where(input => !negatives.Contains(input)).ShouldBeEmpty();
    }

    // A successful parse with no warning; any other outcome is the error's name.
    private static string Parse(FixtureValue value, out IReadOnlyList<ValueReference> references)
    {
        ValueParseError error;
        var ok = value.Type switch
        {
            "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(value.Raw, out _, out error, out references),
            "border" => TokenValueParsers.TryParseBorder(value.Raw, out _, out error, out references),
            "transition" => TokenValueParsers.TryParseTransition(value.Raw, out _, out error, out references),
            "shadow" => TokenValueParsers.TryParseShadow(value.Raw, out _, out error, out references),
            "gradient" => TokenValueParsers.TryParseGradient(value.Raw, out _, out error, out references),
            "typography" => TokenValueParsers.TryParseTypography(value.Raw, out _, out error, out references),
            _ => throw new ArgumentException($"'{value.Type}' is not a composite type.", nameof(value)),
        };
        return ok && error == ValueParseError.None ? Parsed : error.ToString();
    }

    private static List<FixtureValue> CompositeTokens(string input) =>
        RawValues.FromFixture(DtcgFormatSuite.Folder + input).Where(value => value.Type is "strokeStyle" or "border" or "transition" or "shadow" or "gradient" or "typography").ToList();

    private static bool InTypeFolder(string input) =>
        TypeFolders.Any(folder => input.StartsWith("positive/" + folder + "/", StringComparison.Ordinal) || input.StartsWith("negative/" + folder + "/", StringComparison.Ordinal));
}

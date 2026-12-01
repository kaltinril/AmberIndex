using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Conformance;

/// <summary>
/// T02.10.2: the vendored DTCG Format Module 2025.10 suite, driven by its manifest, through a token set (conformance
/// matrix, "Running the official suite against AmberIndex"). Positive fixtures resolve with no error-severity entry in
/// either mode. Each negative fixture is invalid under Strict for the recorded reason (kind and path), is one of the
/// recorded deliberate deviation.
/// </summary>
public sealed class FormatSuiteResolutionTests
{
    // The reason each negative is invalid: an error-severity entry under Strict. Phase 02 judges the structure and the
    // references; Phase 10's typed values judge the value types (F10.1 to F10.9, and the composites, F10.4).
    private static readonly Dictionary<string, (TokenErrorKind Kind, string Path)> ExpectedNegatives = new(StringComparer.Ordinal)
    {
        ["negative/borders/border-composite-color-wrong-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-border"),
        ["negative/borders/border-missing-color.json"] = (TokenErrorKind.TypeMismatch, "invalid-border"),
        ["negative/borders/border-missing-style.json"] = (TokenErrorKind.TypeMismatch, "invalid-border"),
        ["negative/borders/border-missing-width.json"] = (TokenErrorKind.TypeMismatch, "invalid-border"),
        ["negative/borders/border-style-wrong-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-border"),
        ["negative/borders/border-wrong-color-type.json"] = (TokenErrorKind.LegacyValueForm, "invalid-border"), // a "#rrggbb" color, an error under Strict (A27)
        ["negative/colors/color-alpha-out-of-range.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-component-out-of-range.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-components-not-array.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-hex-not-string.json"] = (TokenErrorKind.InvalidColorHex, "invalid-color"),
        ["negative/colors/color-hex-with-alpha.json"] = (TokenErrorKind.InvalidColorHex, "invalid-color"),
        ["negative/colors/color-hex-wrong-format.json"] = (TokenErrorKind.InvalidColorHex, "invalid-color"),
        ["negative/colors/color-hsl-hue-equals-360.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-hsl-negative-lightness.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-hsl-saturation-over-100.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-lab-lightness-over-100.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-lch-negative-chroma.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-missing-colorSpace.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-missing-components.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-mixed-none-and-invalid.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-negative-alpha.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-negative-component.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-oklab-lightness-over-1.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-oklch-hue-equals-360.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/colors/color-unknown-colorSpace.json"] = (TokenErrorKind.UnknownColorSpace, "invalid-color"),
        ["negative/colors/color-wrong-component-count.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/cubicBezier/cubicBezier-negative-x.json"] = (TokenErrorKind.TypeMismatch, "invalid-cubicBezier"),
        ["negative/cubicBezier/cubicBezier-string-value.json"] = (TokenErrorKind.TypeMismatch, "invalid-cubicBezier"),
        ["negative/cubicBezier/cubicBezier-wrong-length.json"] = (TokenErrorKind.TypeMismatch, "invalid-cubicBezier"),
        ["negative/cubicBezier/cubicBezier-x-out-of-range.json"] = (TokenErrorKind.TypeMismatch, "invalid-cubicBezier"),
        ["negative/dimensions/dimension-missing-unit.json"] = (TokenErrorKind.TypeMismatch, "invalid-dimension"),
        ["negative/dimensions/dimension-missing-value.json"] = (TokenErrorKind.TypeMismatch, "invalid-dimension"),
        ["negative/dimensions/dimension-string-value.json"] = (TokenErrorKind.TypeMismatch, "invalid-dimension"),
        ["negative/dimensions/dimension-wrong-unit.json"] = (TokenErrorKind.UnknownUnit, "invalid-dimension"),
        ["negative/durations/duration-missing-unit.json"] = (TokenErrorKind.TypeMismatch, "invalid-duration"),
        ["negative/durations/duration-missing-value.json"] = (TokenErrorKind.TypeMismatch, "invalid-duration"),
        ["negative/durations/duration-wrong-unit.json"] = (TokenErrorKind.UnknownUnit, "invalid-duration"),
        ["negative/fontFamily/fontFamily-number.json"] = (TokenErrorKind.TypeMismatch, "invalid-fontFamily"),
        ["negative/fontFamily/fontFamily-array-with-number.json"] = (TokenErrorKind.TypeMismatch, "invalid-fontFamily"),
        ["negative/fontWeight/fontWeight-unknown-string.json"] = (TokenErrorKind.TypeMismatch, "invalid-fontWeight"),
        ["negative/fontWeight/fontWeight-wrong-case.json"] = (TokenErrorKind.TypeMismatch, "invalid-fontWeight"),
        ["negative/fontWeight/fontWeight-out-of-range-high.json"] = (TokenErrorKind.TypeMismatch, "invalid-fontWeight"),
        ["negative/fontWeight/fontWeight-out-of-range-low.json"] = (TokenErrorKind.TypeMismatch, "invalid-fontWeight"),
        ["negative/gradients/gradient-empty-array.json"] = (TokenErrorKind.TypeMismatch, "invalid-gradient"),
        ["negative/gradients/gradient-missing-color.json"] = (TokenErrorKind.TypeMismatch, "invalid-gradient"),
        ["negative/gradients/gradient-missing-position.json"] = (TokenErrorKind.TypeMismatch, "invalid-gradient"),
        ["negative/gradients/gradient-position-string.json"] = (TokenErrorKind.TypeMismatch, "invalid-gradient"),
        ["negative/group/both-value-and-children.json"] = (TokenErrorKind.ValueAndChildren, "invalid-group"),
        ["negative/group/circular-extends.json"] = (TokenErrorKind.CircularExtends, "circular-extends-a"),
        ["negative/group/extends-nonexistent.json"] = (TokenErrorKind.MissingExtendsTarget, "invalid-group"),
        ["negative/group/extends-token.json"] = (TokenErrorKind.ExtendsTargetNotGroup, "invalid-group"),
        ["negative/metadata/type-not-string.json"] = (TokenErrorKind.InvalidPropertyValue, "invalid-group"),
        ["negative/metadata/deprecated-number.json"] = (TokenErrorKind.InvalidPropertyValue, "invalid-color"),
        ["negative/metadata/deprecated-object.json"] = (TokenErrorKind.InvalidPropertyValue, "invalid-color"),
        ["negative/metadata/description-not-string.json"] = (TokenErrorKind.InvalidPropertyValue, "invalid-color"),
        ["negative/metadata/extensions-not-object.json"] = (TokenErrorKind.InvalidPropertyValue, "invalid-color"),
        ["negative/metadata/unsupported-dollar-property.json"] = (TokenErrorKind.UnknownProperty, "invalid-color"),
        ["negative/metadata/token-missing-type.json"] = (TokenErrorKind.MissingType, "invalid-color"),
        ["negative/metadata/type-unknown.json"] = (TokenErrorKind.UnknownType, "invalid-color"),
        ["negative/metadata/value-null.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/numbers/number-object.json"] = (TokenErrorKind.TypeMismatch, "invalid-number"),
        ["negative/numbers/number-string.json"] = (TokenErrorKind.TypeMismatch, "invalid-number"),
        ["negative/references/circular-reference-chain.json"] = (TokenErrorKind.CircularAlias, "circular-reference-chain-1"),
        ["negative/references/json-pointer-array-as-string.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-number"),
        ["negative/references/json-pointer-circular-with-ref.json"] = (TokenErrorKind.CircularAlias, "invalid-color"),
        ["negative/references/json-pointer-double-slash.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-color"),
        ["negative/references/json-pointer-empty-path.json"] = (TokenErrorKind.InvalidPointer, "invalid-color"),
        ["negative/references/json-pointer-incomplete-dimension.json"] = (TokenErrorKind.TypeMismatch, "invalid-dimension"),
        ["negative/references/json-pointer-malformed-syntax.json"] = (TokenErrorKind.InvalidPointer, "invalid-color"),
        ["negative/references/json-pointer-missing-hash.json"] = (TokenErrorKind.ExternalReference, "invalid-color"),
        ["negative/references/json-pointer-mixed-ref-syntax.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-color"),
        ["negative/references/json-pointer-negative-array-index.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-number"),
        ["negative/references/json-pointer-nonexistent.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-color"),
        ["negative/references/json-pointer-space-in-path.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-color"),
        ["negative/references/json-pointer-to-description.json"] = (TokenErrorKind.PointerTargetNotToken, "invalid-color"),
        ["negative/references/json-pointer-to-group.json"] = (TokenErrorKind.PointerTargetNotToken, "invalid-color"),
        ["negative/references/json-pointer-to-metadata.json"] = (TokenErrorKind.PointerTargetNotToken, "invalid-color"),
        ["negative/references/json-pointer-trailing-slash.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-color"),
        ["negative/references/json-pointer-type-mismatch.json"] = (TokenErrorKind.TypeMismatch, "invalid-dimension"),
        ["negative/references/json-pointer-wrong-array-index.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-number"),
        ["negative/references/json-pointer-wrong-property.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-dimension"),
        ["negative/references/json-pointer-wrong-separator.json"] = (TokenErrorKind.MissingPointerTarget, "invalid-color"),
        ["negative/references/ref-and-value-both-present.json"] = (TokenErrorKind.RefAndValue, "invalid-color"),
        ["negative/references/reference-empty.json"] = (TokenErrorKind.InvalidAliasSyntax, "invalid-color"),
        ["negative/references/reference-nonexistent.json"] = (TokenErrorKind.MissingAliasTarget, "invalid-color"),
        ["negative/references/reference-syntax-missing-brace.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/references/reference-to-wrong-subvalue.json"] = (TokenErrorKind.MissingAliasTarget, "invalid-number"),
        ["negative/references/reference-type-mismatch.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/references/reference-with-spaces.json"] = (TokenErrorKind.MissingAliasTarget, "invalid-color"),
        ["negative/references/self-reference.json"] = (TokenErrorKind.CircularAlias, "self-reference"),
        ["negative/references/dimension-curly-brace-in-subvalue.json"] = (TokenErrorKind.TypeMismatch, "invalid-dimension"),
        ["negative/references/duration-curly-brace-in-subvalue.json"] = (TokenErrorKind.TypeMismatch, "invalid-duration"),
        ["negative/references/color-curly-brace-in-subvalue.json"] = (TokenErrorKind.TypeMismatch, "invalid-color"),
        ["negative/references/cubicBezier-curly-brace-in-subvalue.json"] = (TokenErrorKind.TypeMismatch, "invalid-cubicBezier"),
        ["negative/references/composite-json-pointer-missing-required.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/references/composite-ref-to-number-for-dimension.json"] = (TokenErrorKind.TypeMismatch, "invalid-border"),
        ["negative/references/composite-ref-to-partial-color.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/references/composite-ref-wrong-subvalue-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/references/gradient-ref-to-non-gradient-stop.json"] = (TokenErrorKind.TypeMismatch, "invalid-gradient"),
        ["negative/references/stroke-dashArray-ref-wrong-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/shadows/shadow-array-with-non-object.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/shadows/shadow-missing-blur.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/shadows/shadow-missing-color.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/shadows/shadow-missing-offsetX.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/shadows/shadow-missing-offsetY.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/shadows/shadow-missing-spread.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/shadows/shadow-wrong-inset-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-shadow"),
        ["negative/strokeStyles/strokeStyle-unknown-string.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/strokeStyles/strokeStyle-dashArray-non-dimension.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/strokeStyles/strokeStyle-empty-dashArray.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/strokeStyles/strokeStyle-missing-dashArray.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/strokeStyles/strokeStyle-missing-lineCap.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/strokeStyles/strokeStyle-wrong-lineCap.json"] = (TokenErrorKind.TypeMismatch, "invalid-strokeStyle"),
        ["negative/token-name/token-name-curly-brace.json"] = (TokenErrorKind.InvalidName, "group"),
        ["negative/token-name/token-name-period.json"] = (TokenErrorKind.InvalidName, "group"),
        ["negative/token-name/token-name-starts-with-dollar.json"] = (TokenErrorKind.UnknownProperty, "group"),
        ["negative/transitions/transition-missing-delay.json"] = (TokenErrorKind.TypeMismatch, "invalid-transition"),
        ["negative/transitions/transition-missing-duration.json"] = (TokenErrorKind.TypeMismatch, "invalid-transition"),
        ["negative/transitions/transition-missing-timingFunction.json"] = (TokenErrorKind.TypeMismatch, "invalid-transition"),
        ["negative/typography/typography-composite-dimension-wrong-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
        ["negative/typography/typography-lineHeight-wrong-type.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
        ["negative/typography/typography-missing-fontFamily.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
        ["negative/typography/typography-missing-fontSize.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
        ["negative/typography/typography-missing-fontWeight.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
        ["negative/typography/typography-missing-letterSpacing.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
        ["negative/typography/typography-missing-lineHeight.json"] = (TokenErrorKind.TypeMismatch, "invalid-typography"),
    };

    // Deliberate deviations, each with the ruling it follows.
    private static readonly Dictionary<string, string> Deviations = new(StringComparer.Ordinal)
    {
        // A pointer to a whole token object reads that token's value (matrix A07 (3); spec 7.4.6 and Example 21), so
        // "#/colors/color" resolves like "#/colors/color/$value"; the suite calls it invalid.
        ["negative/references/json-pointer-missing-value.json"] = "A07 (3)",
    };

    public static TheoryData<string> Positives() => Inputs(positive: true);

    public static TheoryData<string> Negatives() => Inputs(positive: false);

    [Theory]
    [MemberData(nameof(Positives))]
    public void A_positive_fixture_resolves_with_no_error(string input)
    {
        foreach (var strict in new[] { false, true })
        {
            Resolve(input, strict).Errors.Where(e => e.Severity == TokenErrorSeverity.Error).ShouldBeEmpty($"{input}, strict: {strict}");
        }
    }

    [Theory]
    [MemberData(nameof(Negatives))]
    public void A_negative_fixture_is_invalid_for_its_recorded_reason(string input)
    {
        var errors = Resolve(input, strict: true).Errors.Where(e => e.Severity == TokenErrorSeverity.Error).ToList();
        if (ExpectedNegatives.TryGetValue(input, out var expected))
        {
            errors.ShouldContain(e => e.Kind == expected.Kind && e.Path == expected.Path, $"{input}: {Describe(errors)}");
        }
        else
        {
            // A deviation: resolving it must not report an error-severity entry, so a change that starts catching one moves
            // it to ExpectedNegatives on purpose.
            errors.ShouldBeEmpty($"{input} is recorded as a deviation: {Describe(errors)}");
        }
    }

    // Every negative in the manifest is in exactly one table, and every table entry is in the manifest.
    [Fact]
    public void Every_negative_fixture_is_recorded_once()
    {
        var negatives = DtcgFormatSuite.Manifest.Where(t => !t.Positive).Select(t => t.Input).ToList();
        foreach (var input in negatives)
        {
            new[] { ExpectedNegatives.ContainsKey(input), Deviations.ContainsKey(input) }
                .Count(recorded => recorded).ShouldBe(1, input);
        }

        ExpectedNegatives.Keys.Concat(Deviations.Keys).OrderBy(i => i, StringComparer.Ordinal)
            .ShouldBe(negatives.OrderBy(i => i, StringComparer.Ordinal));
    }

    private static TokenSet Resolve(string input, bool strict)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(Fixture.ReadBytes(DtcgFormatSuite.Folder + input), new TokenLoadOptions { Strict = strict }));
        return set;
    }

    private static string Describe(IEnumerable<TokenError> errors) => string.Join("; ", errors.Select(e => e.Kind + " at " + e.Path));

    private static TheoryData<string> Inputs(bool positive)
    {
        var inputs = new TheoryData<string>();
        foreach (var (input, isPositive) in DtcgFormatSuite.Manifest)
        {
            if (isPositive == positive)
            {
                inputs.Add(input);
            }
        }

        return inputs;
    }
}

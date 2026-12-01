using System;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// QA rulings on PR #44 for the typed single-value types. S1: until the <c>LegacyValueForm</c> reading, any JSON string
/// for a <c>color</c>, <c>dimension</c> or <c>duration</c> keeps Phase 02's Violation and the raw value. S2: a token left
/// raw by a warning keeps its last good typed value for typed reads, while the raw read returns its current value. S3:
/// a typed read that fails on a value kept raw names the finding that left it raw.
/// </summary>
public sealed class TypedValueRulingTests
{
    // S1: whether or not the pre-2025.10 reader could parse it.
    [Theory]
    [InlineData("color", "\"rgba(0,0,0,.5)\"")]
    [InlineData("color", "\"red\"")]
    [InlineData("color", "\"#ff0000\"")]
    [InlineData("dimension", "\"16\"")]
    [InlineData("dimension", "\"1.5em\"")]
    [InlineData("dimension", "\"16PX\"")]
    [InlineData("dimension", "\"16px\"")]
    [InlineData("duration", "\"fast\"")]
    [InlineData("duration", "\"200ms\"")]
    public void A_string_for_color_dimension_or_duration_keeps_the_older_string_form_warning_and_its_raw_value(string type, string value)
    {
        var json = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")], $"{type} {value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("before the 2025.10 format", Case.Sensitive);
            set.GetRaw("t").GetRawText().ShouldBe(value);
            Info(set, "t").Kind.ShouldBe(TokenValueKind.Raw);
        }
    }

    // S1: the string rule is for those three types only; a string where another type needs an array names the kind.
    [Theory]
    [InlineData("cubicBezier", "\"ease-in\"", "is a JSON string")]
    [InlineData("fontFamily", "12", "is a JSON number")]
    public void A_value_of_the_wrong_JSON_kind_is_named_by_its_kind(string type, string value, string reason)
    {
        var set = Set("{\"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}");

        set.Errors.Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error)]);
        set.Errors[0].Message.ShouldContain(reason, Case.Sensitive);
    }

    // S2: a dimension a later layer gives an unknown unit is kept raw with a warning, and typed reads keep its last good value.
    [Fact]
    public void A_dimension_a_later_layer_leaves_raw_keeps_its_last_good_value_for_typed_reads()
    {
        var set = Set("""{"$type": "dimension", "d": {"$value": {"value": 8, "unit": "px"}}, "a": {"$value": "{d}"}}""");
        set.AddLayer(TokenDocument.Load("""{"d": {"$value": {"value": 8, "unit": "em"}}}"""));

        set.GetDimension("d").ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        set.TryGetDimension("a", out var alias).ShouldBeTrue();
        alias.ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        set.GetRaw("d").GetRawText().ShouldBe("""{"value": 8, "unit": "em"}""");
        set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.UnknownUnit, TokenErrorSeverity.Warning, (string?)"d")]);
    }

    [Fact]
    public void A_color_a_later_layer_writes_as_a_string_keeps_its_last_good_value_for_typed_reads()
    {
        var set = Set("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 1, 0]}}}""");
        set.AddLayer(TokenDocument.Load("""{"c": {"$type": "color", "$value": "#00ff00"}}"""));

        set.GetColor("c").Component1.ShouldBe(1);
        set.GetRaw("c").GetRawText().ShouldBe("\"#00ff00\"");
    }

    // S3: the reason is the finding that left the value raw, not another warning at the same path, and an alias names
    // its target's.
    [Fact]
    public void A_typed_read_of_a_value_kept_raw_names_why()
    {
        var set = Set("""{"t": {"comment": "x", "$type": "dimension", "$value": {"value": 1, "unit": "em"}}, "a": {"$value": "{t}"}}""");
        set.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.InvalidMember, TokenErrorKind.UnknownUnit]);

        var own = Should.Throw<InvalidOperationException>(() => set.GetDimension("t")).Message;
        own.ShouldContain("UnknownUnit", Case.Sensitive);
        own.ShouldNotContain("InvalidMember", Case.Sensitive);
        Should.Throw<InvalidOperationException>(() => set.GetDimension("a")).Message.ShouldContain("UnknownUnit", Case.Sensitive);
    }

    // N3: both type names quoted.
    [Fact]
    public void A_typed_read_of_another_type_quotes_both_type_names()
    {
        var set = Set("""{"n": {"$type": "number", "$value": 1}}""");

        Should.Throw<InvalidOperationException>(() => set.GetDuration("n")).Message.ShouldContain("'number', not 'duration'", Case.Sensitive);
    }

    // S4: a hit allocates nothing for every typed type.
    [Fact]
    public void A_hit_allocates_nothing_for_every_typed_type()
    {
#if NET
        var tokens = Set("""
            {"d": {"$type": "duration", "$value": {"value": 2, "unit": "s"}}, "w": {"$type": "fontWeight", "$value": "bold"},
             "f": {"$type": "fontFamily", "$value": ["Inter", "Arial"]}, "c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}},
             "e": {"$type": "cubicBezier", "$value": [0.25, 0.1, 0.25, 1]}}
            """);
        TokenPath.TryParse("e", out var bezier).ShouldBeTrue();
        var total = 0d;

        var allocated = Support.Allocation.Least(() =>
        {
            total = 0d;
            for (var i = 0; i < 1000; i++)
            {
                total += tokens.GetDuration("d").Value;
                total += tokens.TryGetFontWeight("w", out var weight) ? weight.Value : 0;
                total += tokens.GetFontFamily("f").Names.Count;
                total += tokens.TryGetColor("c", out var color) ? color.Alpha : 0;
                total += tokens.GetCubicBezier(bezier).Y2;
            }
        });

        allocated.ShouldBe(0L);
        total.ShouldBe(1000 * (2 + 700 + 2 + 1 + 1));
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }
}

using System;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.10, T10.10.1, matrix A27: the string forms used before the 2025.10 format (spec 6.8, "SHOULD provide warnings for
/// deprecated patterns") are read as their typed value with the <see cref="TokenErrorKind.LegacyValueForm"/> Violation (a
/// warning, an error under Strict, the value used in both): a CSS hex color as <c>srgb</c>, each channel the byte over 255,
/// and a number directly followed by a unit for a <c>dimension</c> or <c>duration</c>, also as a composite's sub-value.
/// Any other string for these types keeps the <see cref="TokenErrorKind.TypeMismatch"/> Violation and the raw value. A read
/// never rewrites text.
/// </summary>
public sealed class LegacyValueFormTests
{
    public static TheoryData<string, string, object> ReadForms() => new()
    {
        { "color", "\"#ff0000\"", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0) },
        { "color", "\"#F00\"", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0) },
        { "color", "\"#00ff0080\"", new TokenColor(TokenColorSpace.Srgb, 0, 1, 0, 128 / 255d) },
        { "color", "\"#0f08\"", new TokenColor(TokenColorSpace.Srgb, 0, 1, 0, 136 / 255d) },
        { "dimension", "\"16px\"", new TokenDimension(16, TokenDimensionUnit.Px) },
        { "dimension", "\"0.5rem\"", new TokenDimension(0.5, TokenDimensionUnit.Rem) },
        { "dimension", "\"-2px\"", new TokenDimension(-2, TokenDimensionUnit.Px) },
        { "duration", "\"200ms\"", new TokenDuration(200, TokenDurationUnit.Milliseconds) },
        { "duration", "\"0.5s\"", new TokenDuration(0.5, TokenDurationUnit.Seconds) },
    };

    [Theory]
    [MemberData(nameof(ReadForms))]
    public void An_older_string_form_is_read_with_a_LegacyValueForm_Violation(string type, string value, object expected)
    {
        var json = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(json, new TokenLoadOptions { Strict = strict });
            var set = new TokenSet();
            set.AddLayer(document);

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Column)).ShouldBe(
                [(TokenErrorKind.LegacyValueForm, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t", json.IndexOf("$value", StringComparison.Ordinal) + 10)],
                $"{type} {value}, strict: {strict}");
            Typed(set, type).ShouldBe(expected);
            set.GetRaw("t").GetRawText().ShouldBe(value);
            Encoding.UTF8.GetString(document.ToUtf8Bytes()).ShouldBe(json);
        }
    }

    [Theory]
    [InlineData("color")]
    [InlineData("dimension")]
    [InlineData("duration")]
    public void The_message_names_the_older_form_without_quoting_the_value(string type)
    {
        var value = type switch { "color" => "#abcdef", "dimension" => "123px", _ => "456ms" };

        var message = Set("{\"t\": {\"$type\": \"" + type + "\", \"$value\": \"" + value + "\"}}").Errors.Single().Message;

        message.ShouldContain("before the 2025.10 format", Case.Sensitive);
        message.ShouldNotContain(value, Case.Sensitive);
    }

    [Theory]
    [InlineData("color", "\"red\"")]
    [InlineData("color", "\"#ff000\"")]
    [InlineData("color", "\"#gg0000\"")]
    [InlineData("color", "\"rgba(0,0,0,.5)\"")]
    [InlineData("dimension", "\"16em\"")]
    [InlineData("dimension", "\".5rem\"")]
    [InlineData("dimension", "\"16 px\"")]
    [InlineData("dimension", "\"16PX\"")]
    [InlineData("duration", "\"fast\"")]
    [InlineData("duration", "\"\"")]
    public void Another_string_keeps_its_raw_value_with_a_TypeMismatch_Violation(string type, string value)
    {
        var json = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning, (string?)"t")], $"{type} {value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("is not read", Case.Sensitive);
            set.GetRaw("t").GetRawText().ShouldBe(value);
            Info(set, "t").Kind.ShouldBe(TokenValueKind.Raw);
        }
    }

    // A whole-value alias takes its target's value, so the one cause is reported once, at the target.
    [Fact]
    public void An_alias_to_an_older_form_reads_the_value_and_reports_nothing_more()
    {
        var set = Set("""{"$type": "dimension", "a": {"$value": "16px"}, "b": {"$value": "{a}"}}""");

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, (string?)"a")]);
        set.GetDimension("b").ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
    }

    [Fact]
    public void A_composite_with_older_form_sub_values_is_read_with_one_Violation()
    {
        var set = Set("""{"b": {"$type": "border", "$value": {"color": "#ff0000", "width": "1px", "style": "solid"}}}""");

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.LegacyValueForm, (string?)"b")]);
        set.GetBorder("b").ShouldBe(new TokenBorder(
            new TokenColor(TokenColorSpace.Srgb, 1, 0, 0), new TokenDimension(1, TokenDimensionUnit.Px), new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid)));
    }

    // An alias inside a composite to an older-form token reports the one cause once, at the target, as a whole-value alias
    // does; the composite reports the older form only when its own text holds one (under Strict, one error, not two).
    [Theory]
    [InlineData("""{"size": {"$type": "dimension", "$value": "1px"}, "red": {"$type": "color", "$value": "#ff0000"}, "b": {"$type": "border", "$value": {"color": "{red}", "width": "{size}", "style": "solid"}}}""", new[] { "size", "red" })]
    [InlineData("""{"size": {"$type": "dimension", "$value": "1px"}, "b": {"$type": "border", "$value": {"color": "#ff0000", "width": "{size}", "style": "solid"}}}""", new[] { "size", "b" })]
    [InlineData("""{"d": {"$type": "duration", "$value": "200ms"}, "t": {"$type": "transition", "$value": {"duration": "{d}", "delay": {"value": 0, "unit": "ms"}, "timingFunction": [0, 0, 1, 1]}}}""", new[] { "d" })]
    public void An_alias_inside_a_composite_to_an_older_form_is_reported_at_its_target_only(string json, string[] paths)
    {
        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Path)).OrderBy(e => e.Path, StringComparer.Ordinal)
                .ShouldBe(paths.Select(p => (TokenErrorKind.LegacyValueForm, (string?)p)).OrderBy(e => e.Item2, StringComparer.Ordinal), $"strict: {strict}");
        }

        var resolved = Set(json);
        if (resolved.TryGetBorder("b", out var border))
        {
            border.Width.ShouldBe(new TokenDimension(1, TokenDimensionUnit.Px));
            border.Color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
        }
        else
        {
            resolved.GetTransition("t").Duration.ShouldBe(new TokenDuration(200, TokenDurationUnit.Milliseconds));
        }
    }

    // Matrix A27 (decided): a valid number lexeme beyond double is NumberOutOfRange, as in the object form.
    [Fact]
    public void An_older_form_whose_number_overflows_is_NumberOutOfRange()
    {
        var set = Set("""{"t": {"$type": "dimension", "$value": "1e400px"}}""");

        set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.NumberOutOfRange, TokenErrorSeverity.Error, (string?)"t")]);
        set.TryGetDimension("t", out _).ShouldBeFalse();
    }

    [Fact]
    public void A_typed_handle_follows_a_reload_between_the_forms()
    {
        var set = Set("""{"t": {"$type": "color", "$value": "#ff0000"}}""");
        var handle = set.Color("t");
        handle.Value.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));

        set.Reload(0, """{"t": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 1]}}}""");

        handle.Value.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 0, 0, 1));
        set.Errors.ShouldBeEmpty();
    }

    private static object Typed(TokenSet set, string type) => type switch
    {
        "color" => set.GetColor("t"),
        "dimension" => set.GetDimension("t"),
        _ => set.GetDuration("t"),
    };
}

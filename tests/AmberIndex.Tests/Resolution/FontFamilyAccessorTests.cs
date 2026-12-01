using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// F10.8: <c>fontFamily</c> tokens read through <see cref="TokenSet"/> as <see cref="TokenFontFamily"/> (spec 8.3): one
/// name, or an array of names in fallback order. An empty array or an entry that is not a string is an Error-class
/// <see cref="TokenErrorKind.TypeMismatch"/>.
/// </summary>
public sealed class FontFamilyAccessorTests
{
    private const string Json = """
        {"font": {"$type": "fontFamily", "body": {"$value": "Inter"}, "stack": {"$value": ["Inter", "Helvetica Neue", "sans-serif"]},
          "empty": {"$value": ""}, "alias": {"$value": "{font.stack}"}, "pointer": {"$ref": "#/font/body"},
          "ref": {"$value": [{"$ref": "#/font/body/$value"}, {"$ref": "#/font/stack/$value/2"}]}},
         "n": {"$type": "number", "$value": 2}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void A_name_an_array_of_names_and_their_aliases_resolve()
    {
        Tokens.Errors.ShouldBeEmpty();
        Tokens.GetFontFamily("font.body").Names.ShouldBe(["Inter"]);
        Tokens.GetFontFamily("font.stack").Names.ShouldBe(["Inter", "Helvetica Neue", "sans-serif"]);
        Tokens.GetFontFamily("font.empty").Names.ShouldBe([string.Empty]);
        Tokens.GetFontFamily("font.alias").ShouldBe(new TokenFontFamily("Inter", "Helvetica Neue", "sans-serif"));
        Tokens.GetFontFamily("font.pointer").ShouldBe(new TokenFontFamily("Inter"));
        Tokens.GetFontFamily("font.ref").Names.ShouldBe(["Inter", "sans-serif"]);
        Tokens.GetFontFamily(P("font.body")).ShouldBe(new TokenFontFamily("Inter"));
        Tokens.TryGetFontFamily("font.stack", out var stack).ShouldBeTrue();
        stack.Names.Count.ShouldBe(3);
        Tokens.TryGetFontFamily(P("font.stack"), out _).ShouldBeTrue();
        Info(Tokens, "font.stack").Kind.ShouldBe(TokenValueKind.FontFamily);
        Tokens.GetRaw("font.ref").GetRawText().ShouldBe("""[{"$ref": "#/font/body/$value"}, {"$ref": "#/font/stack/$value/2"}]""");
    }

    [Fact]
    public void A_missing_path_is_KeyNotFound_and_another_type_is_InvalidOperation()
    {
        Should.Throw<KeyNotFoundException>(() => Tokens.GetFontFamily("font.missing"));
        Tokens.TryGetFontFamily("font.missing", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetFontFamily("n")).Message.ShouldContain("'number'", Case.Sensitive);
        Tokens.TryGetFontFamily("n", out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Tokens.GetFontWeight("font.body")).Message.ShouldContain("'fontFamily'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => Tokens.GetFontFamily((string)null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetFontFamily((string)null!, out _));
    }

    // Spec 8.3: a string or an array of strings; an empty array names no font (Decisions: WrongArrayLength).
    [Theory]
    [InlineData("[]")]
    [InlineData("[\"Inter\", 1]")]
    [InlineData("[\"Inter\", [\"Arial\"]]")]
    [InlineData("[\"Inter\", \"{font.body}\"]")]
    [InlineData("12")]
    [InlineData("{\"name\": \"Inter\"}")]
    public void A_value_that_is_not_a_font_family_is_a_TypeMismatch_error(string value)
    {
        var json = "{\"font\": {\"body\": {\"$type\": \"fontFamily\", \"$value\": \"Inter\"}}, \"t\": {\"$type\": \"fontFamily\", \"$value\": " + value + "}}";

        foreach (var strict in new[] { false, true })
        {
            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

            set.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe(
                [(TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error, (string?)"t")], $"{value}, strict: {strict}");
            set.Errors[0].Message.ShouldContain("spec 8.3", Case.Sensitive);
            set.TryGetFontFamily("t", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void A_font_family_a_later_layer_breaks_keeps_its_last_good_value()
    {
        var set = Set("""{"f": {"$type": "fontFamily", "$value": ["Inter", "Arial"]}}""");
        set.AddLayer(TokenDocument.Load("""{"f": {"$type": "fontFamily", "$value": []}}"""));

        set.GetFontFamily("f").Names.ShouldBe(["Inter", "Arial"]);
        set.Errors.Select(e => (e.Kind, e.LayerIndex)).ShouldBe([(TokenErrorKind.TypeMismatch, (int?)1)]);
    }

    private static TokenPath P(string text)
    {
        TokenPath.TryParse(text, out var path).ShouldBeTrue();
        return path;
    }
}

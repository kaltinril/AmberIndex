using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// <see cref="TokenColorForm.Hex"/> writes an sRGB color whose channels are exact bytes as <c>"#rrggbb"</c>, or
/// <c>"#rrggbbaa"</c> with an alpha below 1; any other color keeps the object form. Without a form, an edit keeps the form
/// the token already has, and the builder writes the object form.
/// </summary>
public sealed class ColorFormEditTests
{
    private static readonly TokenColor DarkRed = new(TokenColorSpace.Srgb, 156 / 255d, 6 / 255d, 6 / 255d);

    [Fact]
    public void The_builder_writes_a_hex_string_with_the_Hex_form()
    {
        var text = new TokenDocumentBuilder()
            .Token("a", DarkRed, TokenColorForm.Hex)
            .Token("b", new TokenColor(TokenColorSpace.Srgb, 0, 1, 0, 128 / 255d), TokenColorForm.Hex)
            .Build()
            .ToString();

        text.ShouldBe("{\n  \"a\": {\n    \"$type\": \"color\",\n    \"$value\": \"#9c0606\"\n  },\n  \"b\": {\n    \"$type\": \"color\",\n    \"$value\": \"#00ff0080\"\n  }\n}\n");
    }

    [Fact]
    public void The_builder_writes_the_object_form_by_default_and_with_the_Object_form()
    {
        var plain = new TokenDocumentBuilder().Token("a", DarkRed).Build().ToString();

        plain.ShouldContain("\"colorSpace\"", Case.Sensitive);
        new TokenDocumentBuilder().Token("a", DarkRed, TokenColorForm.Object).Build().ToString().ShouldBe(plain);
    }

    // No hex text holds these exactly, so the Hex form falls back to the object form rather than lose anything.
    [Theory]
    [MemberData(nameof(NotHex))]
    public void A_color_no_hex_string_holds_exactly_keeps_the_object_form(TokenColor color)
    {
        var text = new TokenDocumentBuilder().Token("a", color, TokenColorForm.Hex).Build().ToString();

        text.ShouldContain("\"colorSpace\"", Case.Sensitive);
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(text));
        set.GetColor("a").ShouldBe(color);
    }

    public static TheoryData<TokenColor> NotHex() =>
    [
        new TokenColor(TokenColorSpace.Oklch, 0.5, 0.1, 30),
        new TokenColor(TokenColorSpace.Srgb, 0.5, 0, 0),
        new TokenColor(TokenColorSpace.Srgb, 1, 0, 0, 0.5),
        new TokenColor(TokenColorSpace.Srgb, 1, null, 0),
        new TokenColor(TokenColorSpace.Srgb, 1, 0, 0, 1, "#00ff00"),
    ];

    [Fact]
    public void A_matching_hex_fallback_does_not_block_the_hex_string()
    {
        var text = new TokenDocumentBuilder().Token("a", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0, 1, "#FF0000"), TokenColorForm.Hex).Build().ToString();

        text.ShouldContain("\"$value\": \"#ff0000\"", Case.Sensitive);
    }

    [Fact]
    public void SetValue_with_the_Hex_form_replaces_an_object_with_a_hex_string()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}}}""");

        document.SetValue("c", DarkRed, TokenColorForm.Hex).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": "#9c0606"}}""");
        Resolve(document).Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Editing_a_hex_string_color_rewrites_only_the_string(bool explicitHex)
    {
        const string Json = "{\n  // brand\n  \"c\": {\"$type\": \"color\", \"$value\": \"#000000\" /* keep */, \"$description\": \"x\"}\n}\n";
        var document = TokenDocument.Load(Json);

        var result = explicitHex ? document.SetValue("c", DarkRed, TokenColorForm.Hex) : document.SetValue("c", DarkRed);

        result.Error.ShouldBeNull();
        document.ToString().ShouldBe(Json.Replace("#000000", "#9c0606"));
    }

    [Fact]
    public void Editing_a_short_hex_string_color_keeps_a_hex_string()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": "#000"}}""");

        document.SetValue("c", new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 0)).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": "#00000000"}}""");
    }

    [Fact]
    public void Editing_a_hex_string_color_to_a_value_no_hex_holds_writes_the_object_form()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": "#000000"}}""");

        document.SetValue("c", new TokenColor(TokenColorSpace.DisplayP3, 1, 0, 0)).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": {"colorSpace": "display-p3", "components": [1, 0, 0]}}}""");
    }

    [Fact]
    public void SetValue_with_the_Object_form_replaces_a_hex_string_with_an_object()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": "#000000"}}""");

        document.SetValue("c", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0), TokenColorForm.Object).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""");
    }

    [Fact]
    public void Editing_an_object_color_without_a_form_keeps_the_object_form()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}}}""");

        document.SetValue("c", DarkRed).Error.ShouldBeNull();

        document.ToString().ShouldContain("\"colorSpace\": \"srgb\"", Case.Sensitive);
    }

    // An alias is a string too, but not a hex color: an edit replaces it with the object form, as before.
    [Fact]
    public void Editing_an_alias_color_without_a_form_writes_the_object_form()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "color", "$value": "#000000"}, "c": {"$type": "color", "$value": "{a}"}}""");

        document.SetValue("c", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0)).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"a": {"$type": "color", "$value": "#000000"}, "c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""");
    }

    [Fact]
    public void An_equal_value_changes_no_text_in_either_form()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": "#9C0606"}}""");

        document.SetValue("c", DarkRed, TokenColorForm.Hex).Error.ShouldBeNull();

        document.Version.ShouldBe(0);
    }

    [Fact]
    public void A_form_alone_changes_a_hex_string_to_the_object_at_an_equal_value()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": "#9c0606"}}""");

        document.SetValue("c", DarkRed, TokenColorForm.Object).Error.ShouldBeNull();

        document.ToString().ShouldContain("\"colorSpace\"", Case.Sensitive);
        Resolve(document).GetColor("c").ShouldBe(DarkRed);
    }

    [Fact]
    public void A_form_alone_changes_the_object_to_a_hex_string_at_an_equal_value()
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""");

        document.SetValue("c", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0), TokenColorForm.Hex).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": "#ff0000"}}""");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_edit_keeps_the_letter_case_of_a_hex_string(bool explicitForm)
    {
        var document = TokenDocument.Load("""{"c": {"$type": "color", "$value": "#9C0606"}}""");
        var red = new TokenColor(TokenColorSpace.Srgb, 1, 0, 0);

        (explicitForm ? document.SetValue("c", red, TokenColorForm.Hex) : document.SetValue("c", red)).Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"c": {"$type": "color", "$value": "#FF0000"}}""");
    }

    [Fact]
    public void A_hex_string_written_then_read_gives_the_same_color()
    {
        var document = TokenDocument.Create();
        document.AddToken("c", "color", """{"colorSpace": "srgb", "components": [0, 0, 0]}""", null).Error.ShouldBeNull();

        document.SetValue("c", DarkRed, TokenColorForm.Hex).Error.ShouldBeNull();

        var set = Resolve(document);
        set.Errors.ShouldBeEmpty();
        set.GetColor("c").ShouldBe(DarkRed);
        set.GetTokens().Single(t => t.Path == "c").Kind.ShouldBe(TokenValueKind.Color);
    }

    [Fact]
    public void A_Strict_document_refuses_the_Hex_form_because_it_would_add_an_error()
    {
        const string Json = """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}}}""";
        var document = TokenDocument.Load(Json, new TokenLoadOptions { Strict = true });

        var result = document.SetValue("c", DarkRed, TokenColorForm.Hex);

        result.Error!.Kind.ShouldBe(TokenErrorKind.LegacyValueForm);
        document.ToString().ShouldBe(Json);
    }

    private static TokenSet Resolve(TokenDocument document)
    {
        var set = new TokenSet();
        set.AddLayer(document);
        return set;
    }
}

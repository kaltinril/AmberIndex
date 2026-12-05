using System;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The factory picks the editor for each official type and returns null whenever the raw JSON box must stay.</summary>
public sealed class ValueEditorFactoryTests
{
    [Theory]
    [InlineData("number", typeof(NumberEditor))]
    [InlineData("dimension", typeof(DimensionEditor))]
    [InlineData("duration", typeof(DurationEditor))]
    [InlineData("color", typeof(ColorEditor))]
    [InlineData("fontFamily", typeof(FontFamilyEditor))]
    [InlineData("fontWeight", typeof(FontWeightEditor))]
    [InlineData("cubicBezier", typeof(CubicBezierEditor))]
    [InlineData("strokeStyle", typeof(StrokeStyleEditor))]
    [InlineData("border", typeof(BorderEditor))]
    [InlineData("shadow", typeof(ShadowEditor))]
    [InlineData("gradient", typeof(GradientEditor))]
    [InlineData("transition", typeof(TransitionEditor))]
    [InlineData("typography", typeof(TypographyEditor))]
    public Task Each_official_type_gets_its_editor_holding_the_value(string type, Type editorType) => Headless.Run(() =>
    {
        var value = Samples.Get(type);

        var editor = ValueEditorFactory.Create(type, value).ShouldNotBeNull();

        editor.ShouldBeOfType(editorType);
        editor.TokenType.ShouldBe(type);
        editor.Value.ShouldBe(value);
        editor.IsValid.ShouldBeTrue();
        ValueEditorFactory.IsSupported(type).ShouldBeTrue();
    });

    [Theory]
    [InlineData(null)]
    [InlineData("boolean")]
    [InlineData("string")]
    [InlineData("Color")]
    [InlineData("com.example.custom")]
    public Task Unofficial_or_missing_types_have_no_form_editor(string? type) => Headless.Run(() =>
    {
        ValueEditorFactory.Create(type, 1.0).ShouldBeNull();
        ValueEditorFactory.IsSupported(type).ShouldBeFalse();
    });

    [Fact]
    public Task A_missing_or_mismatched_typed_value_has_no_form_editor() => Headless.Run(() =>
    {
        ValueEditorFactory.Create("color", null).ShouldBeNull();
        ValueEditorFactory.Create("color", Samples.Px(4)).ShouldBeNull();
        ValueEditorFactory.Create("dimension", 4.0).ShouldBeNull();
        ValueEditorFactory.Create("fontFamily", default(TokenFontFamily)).ShouldBeNull();
        ValueEditorFactory.Create("fontWeight", default(TokenFontWeight)).ShouldBeNull();
        ValueEditorFactory.Create("shadow", default(TokenShadow)).ShouldBeNull();
        ValueEditorFactory.Create("gradient", default(TokenGradient)).ShouldBeNull();
        ValueEditorFactory.Create("number", double.NaN).ShouldBeNull();
    });

    [Fact]
    public Task A_number_given_as_another_numeric_type_is_edited_as_a_double() => Headless.Run(() =>
    {
        ValueEditorFactory.Create("number", 3).ShouldNotBeNull().Value.ShouldBe(3.0);
        ValueEditorFactory.Create("number", 2.5f).ShouldNotBeNull().Value.ShouldBe(2.5);
    });

    [Theory]
    [InlineData("border", """{ "color": "{color.ink}", "width": { "value": 2, "unit": "px" }, "style": "solid" }""")]
    [InlineData("shadow", """[{ "color": { "colorSpace": "srgb", "components": [0, 0, 0] }, "offsetX": "{space.none}", "offsetY": { "value": 4, "unit": "px" }, "blur": { "value": 12, "unit": "px" }, "spread": { "value": 0, "unit": "px" } }]""")]
    [InlineData("typography", """{ "fontFamily": ["{font.body}", "sans-serif"], "fontSize": { "value": 16, "unit": "px" }, "fontWeight": 600, "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.4 }""")]
    [InlineData("border", """{ "color": { "$ref": "#/color/ink/$value" }, "width": { "value": 2, "unit": "px" }, "style": "solid" }""")]
    [InlineData("color", "\"{color.ink}\"")]
    [InlineData("border", "{ not json")]
    public Task A_value_written_with_a_reference_inside_keeps_the_raw_JSON_box(string type, string writtenJson) => Headless.Run(() =>
        ValueEditorFactory.Create(type, Samples.Get(type), writtenJson).ShouldBeNull());

    [Fact]
    public Task A_value_written_without_references_gets_its_editor() => Headless.Run(() =>
    {
        const string written = """
            // a comment, as lenient files may hold
            { "color": { "colorSpace": "srgb", "components": [0.2, 0.2, 0.2] }, "width": { "value": 2, "unit": "px" }, "style": "solid", }
            """;

        ValueEditorFactory.Create("border", Samples.Get("border"), written).ShouldBeOfType<BorderEditor>();
        ValueEditorFactory.Create("fontFamily", Samples.Get("fontFamily"), """["Inter", "Helvetica {bold}", "sans-serif"]""").ShouldNotBeNull();
    });
}

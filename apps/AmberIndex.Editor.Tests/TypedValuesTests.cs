using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The add dialog's typed values: each official type has a default value its form editor shows, and a typed value is
/// written as the JSON the library's own writer makes.
/// </summary>
public sealed class TypedValuesTests
{
    public static TheoryData<string> OfficialTypes()
    {
        var data = new TheoryData<string>();
        foreach (var type in ValueEditorFactory.SupportedTypes)
        {
            data.Add(type);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(OfficialTypes))]
    public Task Every_official_type_has_a_default_its_form_editor_takes(string type) => Headless.Run(() =>
    {
        var json = TypedValues.DefaultJson(type).ShouldNotBeNull();
        var typed = TypedValues.Read(type, json).ShouldNotBeNull();

        ValueEditorFactory.Create(type, typed, json).ShouldNotBeNull();
    });

    [Theory]
    [MemberData(nameof(OfficialTypes))]
    public void A_typed_value_written_as_json_reads_back_as_the_same_value(string type)
    {
        var typed = TypedValues.Read(type, TypedValues.DefaultJson(type)!).ShouldNotBeNull();

        var json = TypedValues.ToJson(typed);

        TypedValues.Read(type, json).ShouldBe(typed);
    }

    [Fact]
    public void The_default_color_is_black_and_the_default_dimension_is_zero_pixels()
    {
        TypedValues.Read("color", TypedValues.DefaultJson("color")!).ShouldBe(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0));
        TypedValues.Read("dimension", TypedValues.DefaultJson("dimension")!).ShouldBe(new TokenDimension(0, TokenDimensionUnit.Px));
    }

    [Fact]
    public void A_type_without_a_form_editor_has_no_default()
    {
        TypedValues.DefaultJson("boolean").ShouldBeNull();
        TypedValues.Read("boolean", "true").ShouldBeNull();
    }

    [Theory]
    [InlineData("number", "120", "120")]
    [InlineData("dimension", """{ "value": 4, "unit": "px" }""", "4px")]
    [InlineData("duration", """{ "value": 200, "unit": "ms" }""", "200ms")]
    [InlineData("color", """{ "colorSpace": "srgb", "components": [1, 0.5, 0], "hex": "#ff8000" }""", "#ff8000")]
    [InlineData("color", """{ "colorSpace": "srgb", "components": [1, 0.5, 0] }""", "srgb 1, 0.5, 0")]
    [InlineData("fontFamily", """["Inter", "sans-serif"]""", "Inter, sans-serif")]
    [InlineData("string", "\"Hello\"", "Hello")]
    [InlineData("boolean", "true", "true")]
    [InlineData("cubicBezier", "[0.25, 0.1, 0.25, 1]", "0.25, 0.1, 0.25, 1")]
    public void A_value_summary_reads_like_the_value_not_like_json(string type, string json, string expected) =>
        ValueSummary.Format(type, json).ShouldBe(expected);

    [Fact]
    public void A_missing_value_reads_as_no_value() => ValueSummary.Format("number", null).ShouldBe("(no value)");
}

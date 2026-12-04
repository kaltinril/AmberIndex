using System;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// Typed value edits: <see cref="EditorViewModel.EditTypedValue(object)"/> takes exactly the library's typed value kinds and
/// writes them through the matching <c>SetValue</c> overload, byte for byte; <see cref="TokenDetails.TypedValue"/> reads
/// the resolved typed value, and an alias whose resolved value is applied again stays an alias.
/// </summary>
public sealed class TypedValueTests
{
    private const string Game = """
        {
          "speed": { "$type": "number", "$value": 120 },
          "chase": { "$type": "number", "$value": "{speed}" },
          "gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
          "fade": { "$type": "duration", "$value": { "value": 200, "unit": "ms" } },
          "bold": { "$type": "fontWeight", "$value": 700 },
          "body": { "$type": "fontFamily", "$value": ["Inter", "sans-serif"] },
          "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } },
          "ease": { "$type": "cubicBezier", "$value": [0.25, 0.1, 0.25, 1] },
          "dash": { "$type": "strokeStyle", "$value": "dashed" },
          "frame": { "$type": "border", "$value": { "color": "{accent}", "width": "{gap}", "style": "solid" } },
          "lift": { "$type": "shadow", "$value": { "color": "{accent}", "offsetX": "{gap}", "offsetY": "{gap}", "blur": "{gap}", "spread": "{gap}" } },
          "ramp": { "$type": "gradient", "$value": [{ "color": "{accent}", "position": 0 }, { "color": "{accent}", "position": 1 }] },
          "slide": { "$type": "transition", "$value": { "duration": "{fade}", "delay": "{fade}", "timingFunction": "{ease}" } },
          "heading": { "$type": "typography", "$value": { "fontFamily": "{body}", "fontSize": "{gap}", "fontWeight": "{bold}", "letterSpacing": "{gap}", "lineHeight": 1.2 } },
          "flag": { "$type": "boolean", "$value": true },
          "broken": { "$type": "number", "$value": "{missing}" }
        }
        """;

    private static readonly TokenColor Red = new(TokenColorSpace.Srgb, 1, 0, 0);
    private static readonly TokenDimension Eight = new(8, TokenDimensionUnit.Px);

    private static byte[] Expected(Func<TokenDocument, TokenEditResult> edit)
    {
        var document = TokenDocument.Load(Game);
        var set = new TokenSet();
        set.AddLayer(document);
        edit(document).Applied.ShouldBeTrue();
        return document.ToUtf8Bytes();
    }

    public static TheoryData<string, object> Values() => new()
    {
        { "speed", 140.5 },
        { "speed", 0.1f },
        { "speed", 7 },
        { "speed", 9007199254740993L },
        { "speed", 18446744073709551615UL },
        { "gap", Eight },
        { "fade", new TokenDuration(1.5, TokenDurationUnit.Seconds) },
        { "bold", new TokenFontWeight(400) },
        { "body", new TokenFontFamily("Roboto") },
        { "accent", Red },
        { "ease", new TokenCubicBezier(0, 0, 1, 1) },
        { "dash", new TokenStrokeStyle(TokenStrokeStyleKeyword.Dotted) },
        { "frame", new TokenBorder(Red, Eight, new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid)) },
        { "lift", new TokenShadow(new TokenShadowItem(Red, Eight, Eight, Eight, Eight)) },
        { "ramp", new TokenGradient(new TokenGradientStop(Red, 0), new TokenGradientStop(Red, 1)) },
        { "slide", new TokenTransition(new TokenDuration(1, TokenDurationUnit.Seconds), new TokenDuration(0, TokenDurationUnit.Milliseconds), new TokenCubicBezier(0, 0, 1, 1)) },
        { "heading", new TokenTypography(new TokenFontFamily("Roboto"), Eight, new TokenFontWeight(400), Eight, 1.5) },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public async Task A_typed_value_is_written_by_the_matching_SetValue_overload(string path, object value)
    {
        var expected = Expected(document => value switch
        {
            double d => document.SetValue(path, d),
            float f => document.SetValue(path, f),
            int i => document.SetValue(path, i),
            long l => document.SetValue(path, l),
            ulong u => document.SetValue(path, u),
            TokenDimension v => document.SetValue(path, v),
            TokenDuration v => document.SetValue(path, v),
            TokenFontWeight v => document.SetValue(path, v),
            TokenFontFamily v => document.SetValue(path, v),
            TokenColor v => document.SetValue(path, v),
            TokenCubicBezier v => document.SetValue(path, v),
            TokenStrokeStyle v => document.SetValue(path, v),
            TokenBorder v => document.SetValue(path, v),
            TokenShadow v => document.SetValue(path, v),
            TokenGradient v => document.SetValue(path, v),
            TokenTransition v => document.SetValue(path, v),
            TokenTypography v => document.SetValue(path, v),
            _ => throw new InvalidOperationException(),
        });
        var editor = await Editors.OpenAsync(Game);
        editor.Select(path);

        editor.EditTypedValue(value).ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe(path);
        editor.IsDirty.ShouldBeTrue();
        editor.EditMessage.ShouldBeNull();
    }

    [Theory]
    [InlineData("text")]
    [InlineData(true)]
    [InlineData((short)3)]
    public async Task A_value_of_another_kind_is_refused_with_a_message_and_changes_nothing(object value)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("speed");

        editor.EditTypedValue(value).ShouldBeFalse();

        editor.EditMessage.ShouldNotBeNull().ShouldContain(value.GetType().Name, Case.Sensitive);
        editor.EditError.ShouldBeNull();
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task A_value_the_library_refuses_shows_its_error()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("speed");

        editor.EditTypedValue(Red).ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task A_default_value_the_library_cannot_write_is_refused_with_its_message()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("lift");

        editor.EditTypedValue(default(TokenShadow)).ShouldBeFalse();

        editor.EditMessage.ShouldNotBeNull();
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task Applying_an_alias_s_resolved_value_keeps_the_alias()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("chase");

        editor.EditTypedValue(120.0).ShouldBeTrue();
        editor.EditTypedValue(120).ShouldBeTrue();
        editor.EditTypedValue(120L).ShouldBeTrue();
        editor.EditTypedValue(120f).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Details.ShouldNotBeNull().IsAlias.ShouldBeTrue();
        editor.Details.Alias.ShouldBe("{speed}");
    }

    [Fact]
    public async Task Applying_a_composite_s_resolved_value_keeps_its_inner_aliases()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("frame");
        var shown = editor.Details.ShouldNotBeNull().TypedValue.ShouldBeOfType<TokenBorder>();

        editor.EditTypedValue(shown).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
    }

    [Theory]
    [InlineData("speed", typeof(double))]
    [InlineData("chase", typeof(double))]
    [InlineData("gap", typeof(TokenDimension))]
    [InlineData("fade", typeof(TokenDuration))]
    [InlineData("bold", typeof(TokenFontWeight))]
    [InlineData("body", typeof(TokenFontFamily))]
    [InlineData("accent", typeof(TokenColor))]
    [InlineData("ease", typeof(TokenCubicBezier))]
    [InlineData("dash", typeof(TokenStrokeStyle))]
    [InlineData("frame", typeof(TokenBorder))]
    [InlineData("lift", typeof(TokenShadow))]
    [InlineData("ramp", typeof(TokenGradient))]
    [InlineData("slide", typeof(TokenTransition))]
    [InlineData("heading", typeof(TokenTypography))]
    public async Task TypedValue_is_the_resolved_value_of_the_token_s_type(string path, Type type)
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select(path);

        editor.Details.ShouldNotBeNull().TypedValue.ShouldNotBeNull().ShouldBeOfType(type);
    }

    [Fact]
    public async Task TypedValue_holds_the_values_the_set_resolves()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("chase");
        editor.Details.ShouldNotBeNull().TypedValue.ShouldBe(120.0);
        editor.Select("gap");
        editor.Details.ShouldNotBeNull().TypedValue.ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
        editor.Select("frame");
        editor.Details.ShouldNotBeNull().TypedValue.ShouldBe(new TokenBorder(new TokenColor(TokenColorSpace.Srgb, 1, 0.5, 0), new TokenDimension(4, TokenDimensionUnit.Px), new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid)));
    }

    [Theory]
    [InlineData("flag")]
    [InlineData("broken")]
    public async Task TypedValue_is_null_for_a_raw_or_broken_token_and_for_a_group(string path)
    {
        const string WithGroup = """{ "flag": { "$type": "boolean", "$value": true }, "broken": { "$type": "number", "$value": "{missing}" }, "g": { "x": { "$type": "number", "$value": 1 } } }""";
        var editor = await Editors.OpenAsync(WithGroup);

        editor.Select(path);
        editor.Details.ShouldNotBeNull().TypedValue.ShouldBeNull();
        editor.Select("g");
        editor.Details.ShouldNotBeNull().TypedValue.ShouldBeNull();
    }

    [Fact]
    public async Task IsAlias_says_whether_the_value_is_written_as_an_alias()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("chase");
        editor.Details.ShouldNotBeNull().IsAlias.ShouldBeTrue();
        editor.Select("speed");
        editor.Details.ShouldNotBeNull().IsAlias.ShouldBeFalse();
        editor.Select("frame");
        editor.Details.ShouldNotBeNull().IsAlias.ShouldBeFalse();
    }

    [Fact]
    public async Task A_typed_edit_with_no_token_selected_throws()
    {
        var editor = await Editors.OpenAsync("""{ "g": { "x": { "$type": "number", "$value": 1 } } }""");
        Should.Throw<InvalidOperationException>(() => editor.EditTypedValue(1.0));

        editor.Select("g");
        Should.Throw<InvalidOperationException>(() => editor.EditTypedValue(1.0));
        editor.Select("g.x");
        Should.Throw<ArgumentNullException>(() => editor.EditTypedValue(null!)).ParamName.ShouldBe("value");
    }
}

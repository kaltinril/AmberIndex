using System;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's value types article (docs/articles/value-types.md), run and checked.</summary>
public sealed class ValueTypesSnippets
{
    [Fact]
    public void Dimensions()
    {
        var tokens = Values();

        #region dimension
        TokenDimension gap = tokens.GetDimension("size.gap");    // 8 px
        TokenDimension body = tokens.GetDimension("size.body");  // 1.25 rem
        double bodyPixels = body.ToPixels(rootFontSizePixels: 16); // 20
        TokenDimension panel = tokens.GetDimension("size.panel"); // 8 px, through the alias {size.gap}
        #endregion

        (gap.Value, gap.Unit).ShouldBe((8, TokenDimensionUnit.Px));
        (body.Value, body.Unit).ShouldBe((1.25, TokenDimensionUnit.Rem));
        bodyPixels.ShouldBe(20);
        panel.ShouldBe(gap);
    }

    [Fact]
    public void Durations_and_curves()
    {
        var tokens = Values();

        #region duration
        TimeSpan fast = tokens.GetDuration("motion.fast").ToTimeSpan(); // 150 ms
        TimeSpan slow = tokens.GetDuration("motion.slow").ToTimeSpan(); // 500 ms
        TokenCubicBezier ease = tokens.GetCubicBezier("motion.ease");   // X1 0.42, Y1 0, X2 0.58, Y2 1
        #endregion

        fast.ShouldBe(TimeSpan.FromMilliseconds(150));
        slow.ShouldBe(TimeSpan.FromMilliseconds(500));
        (ease.X1, ease.Y1, ease.X2, ease.Y2).ShouldBe((0.42, 0, 0.58, 1));
    }

    [Fact]
    public void Colors()
    {
        var tokens = Values();

        #region color
        TokenColor accent = tokens.GetColor("color.accent");
        // accent.ColorSpace is Srgb, its components 1, 0.4 and 0, accent.Alpha 0.8 and accent.Hex "#ff6600".
        if (accent.TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha))
        {
            // 255, 102, 0, 204: ready for a Color32 or an XNA Color.
        }

        TokenColor glow = tokens.GetColor("color.glow");
        double? hue = glow.Component2; // null: the file writes "none"
        glow.TryToSrgbBytes(out byte r, out byte g, out byte b, out _); // 231, 114, 155: hue none reads as 0
        #endregion

        accent.ColorSpace.ShouldBe(TokenColorSpace.Srgb);
        (accent.Component0, accent.Component1, accent.Component2, accent.Alpha, accent.Hex).ShouldBe((1, 0.4, 0, 0.8, "#ff6600"));
        (red, green, blue, alpha).ShouldBe(((byte)255, (byte)102, (byte)0, (byte)204));
        glow.ColorSpace.ShouldBe(TokenColorSpace.Oklch);
        hue.ShouldBeNull();
        (r, g, b).ShouldBe(((byte)231, (byte)114, (byte)155));
    }

    [Fact]
    public void Fonts()
    {
        var tokens = Values();

        #region font
        var heading = tokens.GetFontFamily("font.heading").Names; // Inter, Helvetica, sans-serif
        var mono = tokens.GetFontFamily("font.mono").Names;       // Fira Code: one name, written as a string
        TokenFontWeight bold = tokens.GetFontWeight("font.bold"); // Value 600, Keyword "semi-bold"
        TokenFontWeight body = tokens.GetFontWeight("font.body"); // Value 400, Keyword null
        #endregion

        heading.ShouldBe(["Inter", "Helvetica", "sans-serif"]);
        mono.ShouldBe(["Fira Code"]);
        (bold.Value, bold.Keyword).ShouldBe((600, "semi-bold"));
        (body.Value, body.Keyword).ShouldBe((400, null));
    }

    [Fact]
    public void Composite_types()
    {
        var tokens = Values();

        #region composite
        TokenShadow card = tokens.GetShadow("card.shadow");   // one shadow object is a one-item shadow
        TokenShadowItem shadow = card.Shadows[0];
        TokenColor color = shadow.Color;                       // {color.accent}, resolved
        TokenDimension offsetX = shadow.OffsetX;               // {size.gap}: 8px
        #endregion

        color.ShouldBe(tokens.GetColor("color.accent"));
        offsetX.ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        shadow.Blur.ShouldBe(new TokenDimension(6, TokenDimensionUnit.Px));
        shadow.Inset.ShouldBeFalse();
    }

    [Fact]
    public void Raw_types()
    {
        var tokens = Values();

        #region raw
        string shadow = tokens.GetRaw("card.shadow").GetRawText();   // any token as written: the shadow, aliases and all
        string godMode = tokens.GetRaw("flags.godMode").GetRawText(); // false: boolean is not a DTCG type
        #endregion

        shadow.ShouldStartWith("{ \"color\": \"{color.accent}\"", Case.Sensitive);
        godMode.ShouldBe("false");
        tokens.Errors.ShouldHaveSingleItem().Kind.ShouldBe(TokenErrorKind.UnknownType);
    }

    [Fact]
    public void The_kind_says_how_to_read_a_token()
    {
        var tokens = Values();

        #region kind
        foreach (TokenInfo info in tokens.GetTokens())
        {
            if (info.Kind == TokenValueKind.Dimension)
            {
                TokenDimension size = tokens.GetDimension(info.Path);
            }
            else if (!info.IsGroup && info.Kind == TokenValueKind.Raw)
            {
                RawTokenValue json = tokens.GetRaw(info.Path);
            }
        }
        #endregion

        tokens.TryGetInfo("card.shadow", out var shadow).ShouldBeTrue();
        shadow!.Kind.ShouldBe(TokenValueKind.Shadow);
        tokens.TryGetInfo("size.panel", out var panel).ShouldBeTrue();
        panel!.Kind.ShouldBe(TokenValueKind.Dimension);
        Should.Throw<InvalidOperationException>(() => tokens.GetColor("size.gap"));
        tokens.TryGetColor("size.gap", out _).ShouldBeFalse();
    }

    private static TokenSet Values()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("values.tokens.json")));
        return tokens;
    }
}

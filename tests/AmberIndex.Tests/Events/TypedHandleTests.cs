using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F10.6: typed handles for every official type Phase 10 resolves (T10.6.1). One handle per path and type, created like
/// the matching <c>Get</c> (a missing path throws, so a typo fails at startup); it updates in place on reload, raises
/// <c>Changed</c> only when its typed value changes, keeps its last good value while the token is in error, and reads
/// without allocating.
/// </summary>
public sealed class TypedHandleTests
{
    private const string Red = """{"colorSpace": "srgb", "components": [1, 0, 0]}""";
    private const string Px1 = """{"value": 1, "unit": "px"}""";

    private static string Json(int size) => $$$$"""
        {"size": {"$type": "dimension", "$value": {"value": {{{{size}}}}, "unit": "px"}},
         "fast": {"$type": "duration", "$value": {"value": 150, "unit": "ms"}},
         "accent": {"$type": "color", "$value": {{{{Red}}}}},
         "bold": {"$type": "fontWeight", "$value": "bold"},
         "font": {"$type": "fontFamily", "$value": ["Inter", "sans-serif"]},
         "ease": {"$type": "cubicBezier", "$value": [0.42, 0, 0.58, 1]},
         "line": {"$type": "strokeStyle", "$value": "dashed"},
         "outline": {"$type": "border", "$value": {"color": "{accent}", "width": "{size}", "style": "solid"}},
         "enter": {"$type": "transition", "$value": {"duration": "{fast}", "delay": {"value": 0, "unit": "ms"}, "timingFunction": "{ease}"}},
         "raised": {"$type": "shadow", "$value": {"color": "{accent}", "offsetX": {{{{Px1}}}}, "offsetY": {{{{Px1}}}}, "blur": "{size}", "spread": {{{{Px1}}}}}},
         "fade": {"$type": "gradient", "$value": [{"color": "{accent}", "position": 0}, {"color": {{{{Red}}}}, "position": 1}]},
         "body": {"$type": "typography", "$value": {"fontFamily": "{font}", "fontSize": "{size}", "fontWeight": "{bold}", "letterSpacing": {{{{Px1}}}}, "lineHeight": 1.5}}}
        """;

    private static TokenSet Set(int size = 8)
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(Json(size)));
        return tokens;
    }

    [Fact]
    public void Every_typed_handle_reads_the_typed_value()
    {
        var tokens = Set();

        tokens.Dimension("size").Value.ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        tokens.Duration("fast").Value.ToTimeSpan().ShouldBe(TimeSpan.FromMilliseconds(150));
        tokens.Color("accent").Value.ShouldBe(tokens.GetColor("accent"));
        tokens.FontWeight("bold").Value.Value.ShouldBe(700);
        tokens.FontFamily("font").Value.Names.Count.ShouldBe(2);
        tokens.CubicBezier("ease").Value.X2.ShouldBe(0.58);
        tokens.StrokeStyle("line").Value.Keyword.ShouldBe(TokenStrokeStyleKeyword.Dashed);
        tokens.Border("outline").Value.Width.Value.ShouldBe(8);
        tokens.Transition("enter").Value.ShouldBe(tokens.GetTransition("enter"));
        tokens.Shadow("raised").Value.Shadows[0].Blur.Value.ShouldBe(8);
        tokens.Gradient("fade").Value.Stops.Count.ShouldBe(2);
        tokens.Typography("body").Value.FontSize.Value.ShouldBe(8);
        TokenPath.TryParse("size", out var size).ShouldBeTrue();
        tokens.Dimension(size).ShouldBeSameAs(tokens.Dimension("size"));
        tokens.Dimension("size").State.IsInError.ShouldBeFalse();
    }

    [Fact]
    public void Creating_a_typed_handle_fails_like_the_matching_Get()
    {
        var tokens = Set();

        Should.Throw<KeyNotFoundException>(() => tokens.Dimension("sise"));
        Should.Throw<InvalidOperationException>(() => tokens.Color("size")).Message.ShouldContain("'dimension'", Case.Sensitive);
        Should.Throw<ArgumentNullException>(() => tokens.Shadow((string)null!));
    }

    // A reload that changes a token raises Changed on its handle and on every handle whose value aliases it, once, with
    // the old and new typed value; a reload that changes nothing a handle reads raises nothing on it.
    [Fact]
    public void A_reload_updates_typed_handles_and_raises_Changed_once_for_what_changed()
    {
        var tokens = Set();
        var size = tokens.Dimension("size");
        var outline = tokens.Border("outline");
        var fast = tokens.Duration("fast");
        var sizes = new List<(TokenDimension Old, TokenDimension New)>();
        var borders = 0;
        var durations = 0;
        size.Changed += (old, now) => sizes.Add((old, now));
        outline.Changed += (_, _) => borders++;
        fast.Changed += (_, _) => durations++;

        tokens.Reload(0, Json(12));

        size.Value.ShouldBe(new TokenDimension(12, TokenDimensionUnit.Px));
        sizes.ShouldBe([(new TokenDimension(8, TokenDimensionUnit.Px), new TokenDimension(12, TokenDimensionUnit.Px))]);
        outline.Value.Width.Value.ShouldBe(12);
        borders.ShouldBe(1);
        durations.ShouldBe(0);
    }

    // A reload that breaks a token keeps its handle's last good value, with the error; fixing it clears the error.
    [Fact]
    public void A_typed_handle_keeps_its_last_good_value_while_the_token_is_in_error()
    {
        var tokens = Set();
        var size = tokens.Dimension("size");
        var raised = tokens.Shadow("raised");
        var changes = 0;
        size.Changed += (_, _) => changes++;

        tokens.Reload(0, Json(8).Replace("\"unit\": \"px\"}},\n \"fast\"", "}},\n \"fast\""));

        size.State.IsInError.ShouldBeTrue();
        size.State.Error!.Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        size.Value.ShouldBe(new TokenDimension(8, TokenDimensionUnit.Px));
        raised.State.IsInError.ShouldBeTrue();
        raised.Value.Shadows[0].Blur.Value.ShouldBe(8);
        changes.ShouldBe(0);

        tokens.Reload(0, Json(8));

        size.State.IsInError.ShouldBeFalse();
        changes.ShouldBe(0);
    }

    // A token whose type a reload changes keeps its handle's last good value, with an error saying why.
    [Fact]
    public void A_typed_handle_on_a_token_of_another_type_now_keeps_its_last_good_value()
    {
        var tokens = Set();
        var size = tokens.Dimension("size");

        tokens.Reload(0, Json(8).Replace("\"size\": {\"$type\": \"dimension\", \"$value\": {\"value\": 8, \"unit\": \"px\"}}", "\"size\": {\"$type\": \"number\", \"$value\": 8}"));

        size.Value.Value.ShouldBe(8);
        size.State.Error!.Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        size.State.Error.Message.ShouldContain("'number'", Case.Sensitive);
    }

    [Fact]
    public void A_typed_handle_read_does_not_allocate()
    {
#if NET
        var tokens = Set();
        var size = tokens.Dimension("size");
        var raised = tokens.Shadow("raised");
        var body = tokens.Typography("body");
        var total = 0d;

        var allocated = Support.Allocation.Least(() =>
        {
            total = 0d;
            for (var i = 0; i < 1000; i++)
            {
                total += size.Value.Value + raised.Value.Shadows.Count + body.State.Value.LineHeight;
            }
        });

        allocated.ShouldBe(0L);
        total.ShouldBe(1000 * (8 + 1 + 1.5));
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }
}

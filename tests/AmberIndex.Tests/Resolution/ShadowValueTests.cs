using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>shadow</c> type (spec 9.6): one shadow object, or an array of them, each with a <c>color</c>, four
/// dimensions and an optional <c>inset</c>, parsed by <see cref="TokenValueParsers.TryParseShadow"/>.
/// </summary>
public sealed class ShadowValueTests
{
    private const string Black = "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}";
    private const string Px0 = "{\"value\": 0, \"unit\": \"px\"}";
    private const string Plain = "{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + "}";

    [Fact]
    public void Spec_example_54_single_shadow_parses_as_one_item()
    {
        const string json = """
            {
              "color": {
                "colorSpace": "srgb",
                "components": [0, 0, 0],
                "alpha": 0.5
              },
              "offsetX": { "value": 0.5, "unit": "rem" },
              "offsetY": { "value": 0.5, "unit": "rem" },
              "blur": { "value": 1.5, "unit": "rem" },
              "spread": { "value": 0, "unit": "rem" }
            }
            """;

        Parse(json, out var shadow).ShouldBe("True None");

        shadow.Shadows.Count.ShouldBe(1);
        var item = shadow.Shadows[0];
        item.Color.ShouldBe(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 0.5));
        (item.OffsetX, item.OffsetY, item.Blur, item.Spread, item.Inset).ShouldBe((
            new TokenDimension(0.5, TokenDimensionUnit.Rem),
            new TokenDimension(0.5, TokenDimensionUnit.Rem),
            new TokenDimension(1.5, TokenDimensionUnit.Rem),
            new TokenDimension(0, TokenDimensionUnit.Rem),
            false));
    }

    [Fact]
    public void Spec_example_54_layered_shadow_keeps_the_array_order()
    {
        const string json = """
            [
              {
                "color": { "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.1 },
                "offsetX": { "value": 0, "unit": "px" },
                "offsetY": { "value": 24, "unit": "px" },
                "blur": { "value": 22, "unit": "px" },
                "spread": { "value": 0, "unit": "px" }
              },
              {
                "color": { "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.2 },
                "offsetX": { "value": 0, "unit": "px" },
                "offsetY": { "value": 42.9, "unit": "px" },
                "blur": { "value": 44, "unit": "px" },
                "spread": { "value": 0, "unit": "px" }
              },
              {
                "color": { "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.3 },
                "offsetX": { "value": 0, "unit": "px" },
                "offsetY": { "value": 64, "unit": "px" },
                "blur": { "value": 64, "unit": "px" },
                "spread": { "value": 0, "unit": "px" }
              }
            ]
            """;

        Parse(json, out var shadow).ShouldBe("True None");

        shadow.Shadows.Select(item => (item.Color.Alpha, item.OffsetY.Value)).ShouldBe([(0.1, 24d), (0.2, 42.9), (0.3, 64d)]);
    }

    [Fact]
    public void Spec_example_54_inner_shadow_is_inset()
    {
        Parse(Plain.Replace("}}", "}, \"inset\": true}"), out var shadow).ShouldBe("True None");

        shadow.Shadows[0].Inset.ShouldBeTrue();
    }

    [Fact]
    public void Inset_false_is_the_same_as_no_inset()
    {
        Parse(Plain.Replace("}}", "}, \"inset\": false}"), out var explicitFalse).ShouldBe("True None");
        Parse(Plain, out var absent).ShouldBe("True None");

        (explicitFalse == absent, explicitFalse.Shadows[0].Inset).ShouldBe((true, false));
    }

    [Fact]
    public void Single_object_and_a_one_element_array_are_equal()
    {
        Parse(Plain, out var single).ShouldBe("True None");
        Parse("[" + Plain + "]", out var array).ShouldBe("True None");

        (single == array, single.GetHashCode() == array.GetHashCode()).ShouldBe((true, true));
    }

    [Theory]
    [InlineData("[]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("\"none\"", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("0", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[" + Plain + ", \"not-a-shadow-object\"]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[" + Plain + ", [" + Plain + "]]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"spread\": " + Px0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + "}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + ", \"inset\": \"true\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + ", \"inset\": 1}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"color\": " + Black + ", \"offsetX\": " + Px0 + ", \"offsetY\": " + Px0 + ", \"blur\": " + Px0 + ", \"spread\": " + Px0 + ", \"inset\": \"{shadow.inset}\"}", nameof(ValueParseError.ReferenceNotAllowed))]
    public void Invalid_shadow_is_rejected_with_the_reason(string json, string expected)
    {
        Parse(json, out _).ShouldBe("False " + expected);
    }

    [Fact]
    public void Ten_thousand_shadows_parse()
    {
        // A cost regression guard with no time assertion: a parse that rescans the whole value per element would make
        // this test crawl.
        var json = "[" + string.Join(", ", Enumerable.Repeat(Plain, 10_000)) + "]";

        Parse(json, out var shadow).ShouldBe("True None");

        shadow.Shadows.Count.ShouldBe(10_000);
    }

    [Fact]
    public void First_bad_shadow_in_document_order_wins()
    {
        Parse("[" + Plain + ", 1, {\"color\": " + Black + "}]", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_6_ShadowStringIsReported()
    {
        Parse("\"0 0 4px black\"", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_6_ShadowMissingSpreadIsReported()
    {
        Parse(Shadow(Black, Px0, Px0, Px0, null), out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_6_ShadowColorDimensionIsReported()
    {
        // A dimension object has no colorSpace or components.
        Parse(Shadow(Px0, Px0, Px0, Px0, Px0), out _).ShouldBe("False MissingProperty");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Spec_9_6_ShadowDimensionNumberIsReported(int position)
    {
        // Spec_9_6_ShadowOffsetXNumberIsReported, ...OffsetYNumber..., ...BlurNumber..., ...SpreadNumber...
        var dimensions = new[] { Px0, Px0, Px0, Px0 };
        dimensions[position] = "4";

        Parse(Shadow(Black, dimensions[0], dimensions[1], dimensions[2], dimensions[3]), out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_2_CompositeWithExtraSubValueIsReported()
    {
        Parse(Plain.Replace("}}", "}, \"opacity\": 0.5}"), out _).ShouldBe("True UnknownMember");
    }

    [Fact]
    public void Equality_compares_every_item_and_member()
    {
        var item = new TokenShadowItem(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0), default, new TokenDimension(2, TokenDimensionUnit.Px), new TokenDimension(4, TokenDimensionUnit.Px), default);
        var shadow = new TokenShadow(item);

        (shadow == new TokenShadow(item), shadow.GetHashCode() == new TokenShadow(item).GetHashCode(), item == new TokenShadowItem(item.Color, item.OffsetX, item.OffsetY, item.Blur, item.Spread, inset: false))
            .ShouldBe((true, true, true));
        (shadow == new TokenShadow(item, item),
                item == new TokenShadowItem(item.Color, item.OffsetX, item.OffsetY, item.Blur, item.Spread, inset: true),
                item == new TokenShadowItem(item.Color, item.OffsetX, item.OffsetY, item.Blur, new TokenDimension(1, TokenDimensionUnit.Px)))
            .ShouldBe((false, false, false));
    }

    [Fact]
    public void Constructor_copies_its_input_and_the_list_is_read_only()
    {
        var items = new[] { new TokenShadowItem(default, default, default, default, default) };
        var shadow = new TokenShadow(items);

        items[0] = new TokenShadowItem(default, default, default, default, default, inset: true);

        shadow.Shadows[0].Inset.ShouldBeFalse();
        Should.Throw<NotSupportedException>(() => ((IList<TokenShadowItem>)shadow.Shadows)[0] = default);
    }

    [Fact]
    public void Constructor_rejects_null_and_empty()
    {
        Should.Throw<ArgumentNullException>(() => new TokenShadow(null!)).ParamName.ShouldBe("shadows");
        Should.Throw<ArgumentException>(() => new TokenShadow(Array.Empty<TokenShadowItem>())).ParamName.ShouldBe("shadows");
        Should.Throw<ArgumentNullException>(() => new TokenShadow((IEnumerable<TokenShadowItem>)null!)).ParamName.ShouldBe("shadows");
        Should.Throw<ArgumentException>(() => new TokenShadow(new List<TokenShadowItem>())).ParamName.ShouldBe("shadows");
    }

    [Fact]
    public void Enumerable_constructor_copies_its_input()
    {
        var items = new List<TokenShadowItem> { new(default, default, default, default, default) };
        var shadow = new TokenShadow(items);

        items.Add(new TokenShadowItem(default, default, default, default, default, true));

        (shadow.Shadows.Count, shadow == new TokenShadow(new TokenShadowItem(default, default, default, default, default))).ShouldBe((1, true));
    }

    [Fact]
    public void Shadow_item_without_inset_is_a_drop_shadow()
    {
        var spread = new TokenDimension(1, TokenDimensionUnit.Px);

        (new TokenShadowItem(default, default, default, default, spread).Inset, new TokenShadowItem(default, default, default, default, spread, true).Inset)
            .ShouldBe((false, true));
    }

    [Fact]
    public void Default_has_no_shadows()
    {
        default(TokenShadow).Shadows.ShouldBeEmpty();
    }

    [Fact]
    public void ToString_lists_each_shadow()
    {
        var outer = new TokenShadowItem(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 0.5), default, new TokenDimension(2, TokenDimensionUnit.Px), new TokenDimension(4, TokenDimensionUnit.Px), default);
        var inner = new TokenShadowItem(new TokenColor(TokenColorSpace.Srgb, 1, 1, 1), default, default, default, default, inset: true);

        new TokenShadow(outer, inner).ToString().ShouldBe("0px 2px 4px 0px srgb(0 0 0 / 0.5), inset 0px 0px 0px 0px srgb(1 1 1)");
    }

    private static string Shadow(string color, string offsetX, string offsetY, string blur, string? spread) =>
        "{\"color\": " + color + ", \"offsetX\": " + offsetX + ", \"offsetY\": " + offsetY + ", \"blur\": " + blur + (spread is null ? string.Empty : ", \"spread\": " + spread) + "}";

    private static string Parse(string json, out TokenShadow shadow) =>
        TokenValueParsers.TryParseShadow(RawValues.InFile(json, "shadow"), out shadow, out var error, out _) + " " + error;
}

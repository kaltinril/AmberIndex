using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>strokeStyle</c> type (spec 9.3): one of eight keywords, or an object with a <c>dashArray</c> of dimensions
/// and a <c>lineCap</c>, parsed by <see cref="TokenValueParsers.TryParseStrokeStyle"/>.
/// </summary>
public sealed class StrokeStyleValueTests
{
    [Theory]
    [InlineData("solid", TokenStrokeStyleKeyword.Solid)]
    [InlineData("dashed", TokenStrokeStyleKeyword.Dashed)]
    [InlineData("dotted", TokenStrokeStyleKeyword.Dotted)]
    [InlineData("double", TokenStrokeStyleKeyword.Double)]
    [InlineData("groove", TokenStrokeStyleKeyword.Groove)]
    [InlineData("ridge", TokenStrokeStyleKeyword.Ridge)]
    [InlineData("outset", TokenStrokeStyleKeyword.Outset)]
    [InlineData("inset", TokenStrokeStyleKeyword.Inset)]
    public void Spec_9_3_1_keyword_parses(string keyword, TokenStrokeStyleKeyword expected)
    {
        Parse("\"" + keyword + "\"", out var style).ShouldBe("True None");

        (style.Keyword, style.DashArray.Count, style.LineCap).ShouldBe((expected, 0, (TokenLineCap?)null));
    }

    [Fact]
    public void Spec_example_48_object_form_parses()
    {
        const string json = """
            {
              "dashArray": [
                { "value": 0.5, "unit": "rem" },
                { "value": 0.25, "unit": "rem" }
              ],
              "lineCap": "round"
            }
            """;

        Parse(json, out var style).ShouldBe("True None");

        style.Keyword.ShouldBeNull();
        style.DashArray.ShouldBe([new TokenDimension(0.5, TokenDimensionUnit.Rem), new TokenDimension(0.25, TokenDimensionUnit.Rem)]);
        style.LineCap.ShouldBe(TokenLineCap.Round);
    }

    [Theory]
    [InlineData("round", TokenLineCap.Round)]
    [InlineData("butt", TokenLineCap.Butt)]
    [InlineData("square", TokenLineCap.Square)]
    public void Every_line_cap_parses(string lineCap, TokenLineCap expected)
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"" + lineCap + "\"}", out var style).ShouldBe("True None");

        style.LineCap.ShouldBe(expected);
    }

    [Fact]
    public void Odd_dash_array_is_kept_as_written()
    {
        Parse("{\"dashArray\": [{\"value\": 4, \"unit\": \"px\"}, {\"value\": 2, \"unit\": \"px\"}, {\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"butt\"}", out var style)
            .ShouldBe("True None");

        style.DashArray.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData("\"wavy\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"Dashed\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("\"\"", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("1", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("null", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[\"solid\"]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"lineCap\": \"round\"}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}]}", nameof(ValueParseError.MissingProperty))]
    [InlineData("{\"dashArray\": [], \"lineCap\": \"round\"}", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("{\"dashArray\": [5, 3], \"lineCap\": \"round\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"dashArray\": \"dashed\", \"lineCap\": \"round\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"dashArray\": \"{dash.pattern}\", \"lineCap\": \"round\"}", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"beveled\"}", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"Round\"}", nameof(ValueParseError.InvalidKeyword))]
    [InlineData("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": 1}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"{cap.round}\"}", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("{\"dashArray\": [{\"value\": 1, \"unit\": \"em\"}], \"lineCap\": \"round\"}", nameof(ValueParseError.UnknownUnit))]
    [InlineData("{\"dashArray\": [{\"value\": \"{n}\", \"unit\": \"px\"}], \"lineCap\": \"round\"}", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("{\"dashArray\": [{\"value\": 1e400, \"unit\": \"px\"}], \"lineCap\": \"round\"}", nameof(ValueParseError.NumberOutOfRange))]
    public void Invalid_stroke_style_is_rejected_with_the_reason(string json, string expected)
    {
        Parse(json, out _).ShouldBe("False " + expected);
    }

    [Fact]
    public void Members_are_checked_in_a_fixed_order_whatever_the_file_order()
    {
        // dashArray is checked before lineCap, so its missing member wins over the bad lineCap written first.
        Parse("{\"lineCap\": \"beveled\"}", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Error_class_reason_replaces_a_violation_class_one()
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"em\"}], \"lineCap\": \"beveled\"}", out _).ShouldBe("False InvalidKeyword");
    }

    [Fact]
    public void First_bad_dash_in_document_order_wins()
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}, 5, {\"unit\": \"px\"}], \"lineCap\": \"round\"}", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Legacy_dimension_string_in_the_dash_array_parses_with_the_warning()
    {
        Parse("{\"dashArray\": [\"4px\"], \"lineCap\": \"round\"}", out var style).ShouldBe("True LegacyStringForm");

        style.DashArray.ShouldBe([new TokenDimension(4, TokenDimensionUnit.Px)]);
    }

    [Fact]
    public void Comments_and_trailing_commas_are_accepted()
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}, /* gap */ {\"value\": 2, \"unit\": \"px\"},], \"lineCap\": \"round\",}", out var style)
            .ShouldBe("True None");

        style.DashArray.Count.ShouldBe(2);
    }

    [Fact]
    public void Spec_9_3_StrokeStyleNumberIsReported()
    {
        Parse("2", out _).ShouldBe("False WrongJsonKind");
    }

    [Fact]
    public void Spec_9_3_1_UnknownStrokeKeywordIsReported()
    {
        Parse("\"wavy\"", out _).ShouldBe("False InvalidKeyword");
    }

    [Fact]
    public void Spec_9_3_2_StrokeObjectMissingLineCapIsReported()
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}]}", out _).ShouldBe("False MissingProperty");
    }

    [Fact]
    public void Spec_9_2_CompositeWithExtraSubValueIsReported()
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"round\", \"dashOffset\": 2}", out var style).ShouldBe("True UnknownMember");

        style.LineCap.ShouldBe(TokenLineCap.Round);
    }

    [Fact]
    public void Equality_compares_the_form_and_every_member_as_written()
    {
        var dashes = new[] { new TokenDimension(1, TokenDimensionUnit.Px), new TokenDimension(2, TokenDimensionUnit.Px) };
        var style = new TokenStrokeStyle(dashes, TokenLineCap.Round);

        (style == new TokenStrokeStyle(dashes, TokenLineCap.Round), style.GetHashCode() == new TokenStrokeStyle(dashes, TokenLineCap.Round).GetHashCode())
            .ShouldBe((true, true));
        (style == new TokenStrokeStyle(dashes, TokenLineCap.Butt), style == new TokenStrokeStyle([dashes[0]], TokenLineCap.Round), style == new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed))
            .ShouldBe((false, false, false));
        (new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed) == new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed), new TokenStrokeStyle(TokenStrokeStyleKeyword.Dashed) == new TokenStrokeStyle(TokenStrokeStyleKeyword.Dotted))
            .ShouldBe((true, false));
    }

    [Fact]
    public void Constructor_copies_its_input_and_the_list_is_read_only()
    {
        var dashes = new[] { new TokenDimension(1, TokenDimensionUnit.Px) };
        var style = new TokenStrokeStyle(dashes, TokenLineCap.Round);

        dashes[0] = new TokenDimension(9, TokenDimensionUnit.Px);

        style.DashArray.ShouldBe([new TokenDimension(1, TokenDimensionUnit.Px)]);
        Should.Throw<NotSupportedException>(() => ((IList<TokenDimension>)style.DashArray)[0] = default);
    }

    [Fact]
    public void Constructors_reject_what_no_file_can_hold()
    {
        Should.Throw<ArgumentNullException>(() => new TokenStrokeStyle(null!, TokenLineCap.Round)).ParamName.ShouldBe("dashArray");
        Should.Throw<ArgumentException>(() => new TokenStrokeStyle(Array.Empty<TokenDimension>(), TokenLineCap.Round)).ParamName.ShouldBe("dashArray");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenStrokeStyle([default], (TokenLineCap)3)).ParamName.ShouldBe("lineCap");
        Should.Throw<ArgumentOutOfRangeException>(() => new TokenStrokeStyle((TokenStrokeStyleKeyword)8)).ParamName.ShouldBe("keyword");
    }

    [Fact]
    public void Every_keyword_and_line_cap_is_in_the_parse_tables()
    {
        // Spec 9.3.1 lists eight keywords and 9.3.2 three line caps; each enum member must parse from its own name.
        var keywords = ((TokenStrokeStyleKeyword[])Enum.GetValues(typeof(TokenStrokeStyleKeyword))).ToList();
        var lineCaps = ((TokenLineCap[])Enum.GetValues(typeof(TokenLineCap))).ToList();

        (keywords.Count, lineCaps.Count).ShouldBe((8, 3));
        keywords.Select(keyword => Keyword(new TokenStrokeStyle(keyword).ToString())).ShouldBe(keywords.Select(keyword => (TokenStrokeStyleKeyword?)keyword));
        lineCaps.Select(lineCap => LineCap(lineCap.ToString().ToLowerInvariant())).ShouldBe(lineCaps.Select(lineCap => (TokenLineCap?)lineCap));
    }

    [Fact]
    public void Default_is_solid()
    {
        var style = default(TokenStrokeStyle);

        (style.Keyword, style.DashArray.Count, style.LineCap, style == new TokenStrokeStyle(TokenStrokeStyleKeyword.Solid))
            .ShouldBe((TokenStrokeStyleKeyword.Solid, 0, (TokenLineCap?)null, true));
    }

    [Fact]
    public void ToString_gives_the_keyword_or_the_dashes_and_cap()
    {
        new TokenStrokeStyle(TokenStrokeStyleKeyword.Outset).ToString().ShouldBe("outset");
        new TokenStrokeStyle([new TokenDimension(0.5, TokenDimensionUnit.Rem), new TokenDimension(0.25, TokenDimensionUnit.Rem)], TokenLineCap.Square)
            .ToString().ShouldBe("[0.5rem, 0.25rem] square");
    }

    private static TokenStrokeStyleKeyword? Keyword(string name)
    {
        Parse("\"" + name + "\"", out var style).ShouldBe("True None");
        return style.Keyword;
    }

    private static TokenLineCap? LineCap(string name)
    {
        Parse("{\"dashArray\": [{\"value\": 1, \"unit\": \"px\"}], \"lineCap\": \"" + name + "\"}", out var style).ShouldBe("True None");
        return style.LineCap;
    }

    private static string Parse(string json, out TokenStrokeStyle style) =>
        TokenValueParsers.TryParseStrokeStyle(RawValues.InFile(json, "strokeStyle"), out style, out var error, out _) + " " + error;
}

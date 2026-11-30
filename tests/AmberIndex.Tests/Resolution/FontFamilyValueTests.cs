using System;
using System.Collections.Generic;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The <c>fontFamily</c> type (spec 8.3): one name, or a non-empty array of names in fallback order, parsed by
/// <see cref="TokenValueParsers.TryParseFontFamily"/>.
/// </summary>
public sealed class FontFamilyValueTests
{
    [Fact]
    public void Single_string_is_a_one_name_family()
    {
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("\"Helvetica Neue\"", "fontFamily"), out var family, out var error).ShouldBeTrue();

        error.ShouldBe(ValueParseError.None);
        family.Names.ShouldBe(["Helvetica Neue"]);
    }

    [Fact]
    public void Array_keeps_the_fallback_order()
    {
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("[\"Arial\", \"Helvetica\", \"sans-serif\"]", "fontFamily"), out var family, out _).ShouldBeTrue();

        family.Names.ShouldBe(["Arial", "Helvetica", "sans-serif"]);
    }

    [Fact]
    public void Escapes_are_decoded()
    {
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("[\"Caf\\u00e9 Sans\", \"\\\"Quoted\\\"\"]", "fontFamily"), out var family, out _).ShouldBeTrue();

        family.Names.ShouldBe(["Café Sans", "\"Quoted\""]);
    }

    [Theory]
    [InlineData("[]", nameof(ValueParseError.WrongArrayLength))]
    [InlineData("[\"Arial\", 123, \"sans-serif\"]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[\"Arial\", null]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("[[\"Arial\"]]", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("123", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("{\"name\": \"Arial\"}", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("true", nameof(ValueParseError.WrongJsonKind))]
    [InlineData("\"{font.family.base}\"", nameof(ValueParseError.UnresolvedReference))]
    [InlineData("[\"{font.family.base}\", \"serif\"]", nameof(ValueParseError.ReferenceNotAllowed))]
    [InlineData("[{\"$ref\": \"#/font/family/base/$value\"}, \"serif\"]", nameof(ValueParseError.UnresolvedReference))]
    public void Invalid_font_family_is_rejected_with_the_reason(string json, string expected)
    {
        var ok = TokenValueParsers.TryParseFontFamily(RawValues.InFile(json, "fontFamily"), out _, out var error);

        (ok, error.ToString()).ShouldBe((false, expected));
    }

    [Fact]
    public void Spec_8_3_FontFamilyArrayWithNumberIsReported()
    {
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("[\"Arial\", 123]", "fontFamily"), out _, out var error).ShouldBeFalse();

        error.ShouldBe(ValueParseError.WrongJsonKind);
    }

    [Fact]
    public void One_name_and_a_one_element_array_are_equal()
    {
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("\"Monaco\"", "fontFamily"), out var single, out _).ShouldBeTrue();
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("[\"Monaco\"]", "fontFamily"), out var array, out _).ShouldBeTrue();

        (single == array, single.GetHashCode() == array.GetHashCode()).ShouldBe((true, true));
    }

    [Fact]
    public void Names_compare_ordinally_and_in_order()
    {
        var family = new TokenFontFamily("Arial", "serif");

        (family == new TokenFontFamily("arial", "serif"), family == new TokenFontFamily("serif", "Arial"), family == new TokenFontFamily("Arial"))
            .ShouldBe((false, false, false));
    }

    [Fact]
    public void Constructor_copies_its_input()
    {
        var names = new[] { "Arial", "serif" };
        var family = new TokenFontFamily(names);

        names[0] = "Changed";

        family.Names.ShouldBe(["Arial", "serif"]);
    }

    [Fact]
    public void Names_cannot_be_changed_through_a_cast()
    {
        var family = new TokenFontFamily("Arial");

        Should.Throw<NotSupportedException>(() => ((IList<string>)family.Names)[0] = "Changed");
    }

    [Fact]
    public void Constructor_rejects_null_empty_and_null_names()
    {
        Should.Throw<ArgumentNullException>(() => new TokenFontFamily(null!)).ParamName.ShouldBe("names");
        Should.Throw<ArgumentException>(() => new TokenFontFamily(Array.Empty<string>())).ParamName.ShouldBe("names");
        Should.Throw<ArgumentException>(() => new TokenFontFamily("Arial", null!)).ParamName.ShouldBe("names");
    }

    [Fact]
    public void Empty_name_is_accepted()
    {
        TokenValueParsers.TryParseFontFamily(RawValues.InFile("[\"\", \"serif\"]", "fontFamily"), out var family, out var error).ShouldBeTrue();

        (family.Names.Count, family.Names[0], error).ShouldBe((2, "", ValueParseError.None));
    }

    [Fact]
    public void Default_has_no_names()
    {
        default(TokenFontFamily).Names.ShouldBeEmpty();
    }

    [Fact]
    public void ToString_lists_the_names_in_order()
    {
        new TokenFontFamily("Arial", "Helvetica", "sans-serif").ToString().ShouldBe("Arial, Helvetica, sans-serif");
    }
}

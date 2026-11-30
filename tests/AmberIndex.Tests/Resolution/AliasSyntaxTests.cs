using System;
using AmberIndex.Reading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Curly-brace reference syntax on a decoded JSON string (spec 7.1.1, 7.4.4, 7.4.5, 7.4.6; conformance
/// matrix A15 and A16). Kind and error expectations are member names, because those enums are internal.
/// </summary>
public sealed class AliasSyntaxTests
{
    [Theory]
    [InlineData("{a.b}", "a.b")]
    [InlineData("{a}", "a")]
    [InlineData("{brand colors.primary}", "brand colors.primary")]
    [InlineData("{ colors . color }", " colors . color ")]
    [InlineData("{color.accent.$root}", "color.accent.$root")]
    [InlineData("{color.accent}", "color.accent")]
    [InlineData("{$root}", "$root")]
    [InlineData("{font-size}", "font-size")]
    [InlineData("{FONT-SIZE}", "FONT-SIZE")]
    [InlineData("{opacity.50%}", "opacity.50%")]
    [InlineData("{Größe.café}", "Größe.café")]
    [InlineData("{色.青}", "色.青")]
    public void Whole_string_reference_parses_to_its_path(string value, string expectedPath)
    {
        AliasSyntax.Parse(value, out var path, out var error).ToString().ShouldBe("Reference");

        error.ShouldBe(PathSyntaxError.None);
        path.Text.ShouldBe(expectedPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.b")]
    [InlineData("{")]
    [InlineData("}")]
    [InlineData("}{")]
    [InlineData("{a")]
    [InlineData("a}")]
    [InlineData(" {a}")]
    [InlineData("{a} ")]
    [InlineData("\t{a}")]
    [InlineData("{a.b}px")]
    [InlineData("calc({a} * 2)")]
    [InlineData("use {x} here")]
    public void String_that_is_not_wholly_braced_is_plain_text(string value)
    {
        AliasSyntax.Parse(value, out var path, out var error).ToString().ShouldBe("NotAReference");

        error.ShouldBe(PathSyntaxError.None);
        path.ShouldBe(default(TokenPath));
    }

    [Theory]
    [InlineData("{}", "Empty")]
    [InlineData("{a..b}", "EmptySegment")]
    [InlineData("{.a}", "EmptySegment")]
    [InlineData("{a.}", "EmptySegment")]
    [InlineData("{.}", "EmptySegment")]
    [InlineData("{{a}}", "InvalidCharacter")]
    [InlineData("{a}{b}", "InvalidCharacter")]
    [InlineData("{a{b}", "InvalidCharacter")]
    [InlineData("{a}b}", "InvalidCharacter")]
    [InlineData("{$foo}", "LeadingDollar")]
    [InlineData("{a.$value}", "LeadingDollar")]
    [InlineData("{a.$root.b}", "MisplacedRoot")]
    public void Malformed_whole_string_reference_is_invalid_with_its_reason(string value, string expectedError)
    {
        AliasSyntax.Parse(value, out var path, out var error).ToString().ShouldBe("Invalid");

        error.ToString().ShouldBe(expectedError);
        path.ShouldBe(default(TokenPath));
    }

    [Fact]
    public void Null_value_is_a_programmer_error()
    {
        Should.Throw<ArgumentNullException>(() => AliasSyntax.Parse(null!, out _, out _)).ParamName.ShouldBe("value");
    }
}

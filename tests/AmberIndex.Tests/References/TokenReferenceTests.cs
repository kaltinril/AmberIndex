using System;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.References;

/// <summary><see cref="TokenReference"/>: reading and writing <c>Property = {Alias:Token.Path}</c> and the bare <c>{Alias:Token.Path}</c>.</summary>
public sealed class TokenReferenceTests
{
    [Fact]
    public void A_property_line_parses_into_its_three_parts()
    {
        TokenReference.TryParse("RelativeX = {Boss:Shubby.Eye.SpreadRight}", out var reference).ShouldBeTrue();

        reference.Property.ShouldBe("RelativeX");
        reference.Alias.ShouldBe("Boss");
        reference.Path.ShouldBe("Shubby.Eye.SpreadRight");
    }

    [Fact]
    public void A_bare_reference_parses_with_no_property()
    {
        TokenReference.TryParse("{Boss:Shubby.Eye.SpreadRight}", out var reference).ShouldBeTrue();

        reference.Property.ShouldBeNull();
        reference.Alias.ShouldBe("Boss");
        reference.Path.ShouldBe("Shubby.Eye.SpreadRight");
    }

    [Theory]
    [InlineData("RelativeX={Boss:Eye.Spread}")]
    [InlineData("  RelativeX   =   {  Boss  :  Eye.Spread  }  ")]
    [InlineData("\tRelativeX =\t{Boss:Eye.Spread}\r\n")]
    public void Whitespace_around_each_part_is_dropped(string text)
    {
        TokenReference.TryParse(text, out var reference).ShouldBeTrue();

        reference.ShouldBe(new TokenReference("RelativeX", "Boss", "Eye.Spread"));
    }

    [Fact]
    public void The_path_may_hold_a_colon_or_an_equals_sign_after_the_alias()
    {
        TokenReference.TryParse("X = {Boss:a:b=c}", out var reference).ShouldBeTrue();

        reference.Alias.ShouldBe("Boss");
        reference.Path.ShouldBe("a:b=c");
    }

    [Theory]
    [InlineData("RelativeX = {Boss:Eye.Spread}")]
    [InlineData("{Boss:Eye.Spread}")]
    [InlineData("Color.R = {My Tokens:color.$root}")]
    public void Formatting_writes_the_stored_form_and_reads_back_equal(string text)
    {
        TokenReference.TryParse(text, out var reference).ShouldBeTrue();

        reference.ToString().ShouldBe(text);
        TokenReference.TryParse(reference.ToString(), out var again).ShouldBeTrue();
        again.ShouldBe(reference);
        again.GetHashCode().ShouldBe(reference.GetHashCode());
    }

    [Fact]
    public void ReferenceText_is_the_braced_part_alone()
    {
        new TokenReference("RelativeX", "Boss", "Eye.Spread").ReferenceText.ShouldBe("{Boss:Eye.Spread}");
        new TokenReference("Boss", "Eye.Spread").ToString().ShouldBe("{Boss:Eye.Spread}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("RelativeX")]
    [InlineData("RelativeX {Boss:Eye}")]
    [InlineData(" = {Boss:Eye}")]
    [InlineData("RelativeX = Boss:Eye")]
    [InlineData("RelativeX = {Boss:Eye")]
    [InlineData("RelativeX = Boss:Eye}")]
    [InlineData("RelativeX = {}")]
    [InlineData("RelativeX = {BossEye}")]
    [InlineData("RelativeX = {:Eye}")]
    [InlineData("RelativeX = {Boss:}")]
    [InlineData("RelativeX = {  :  }")]
    [InlineData("RelativeX = {Boss:{Eye}}")]
    [InlineData("RelativeX = {Boss:Eye}}")]
    [InlineData("RelativeX = {{Boss:Eye}")]
    [InlineData("RelativeX = {Boss:Eye} extra")]
    [InlineData("Rel{X} = {Boss:Eye}")]
    [InlineData("{Boss:Eye} = {Boss:Eye}")]
    [InlineData("{Boss}")]
    public void Malformed_text_does_not_parse(string? text)
    {
        TokenReference.TryParse(text, out var reference).ShouldBeFalse();
        reference.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "Boss", "Eye")]
    [InlineData("Rel=X", "Boss", "Eye")]
    [InlineData(" X", "Boss", "Eye")]
    [InlineData("X", "", "Eye")]
    [InlineData("X", "Bo:ss", "Eye")]
    [InlineData("X", "{Boss", "Eye")]
    [InlineData("X", "Boss ", "Eye")]
    [InlineData("X", "Boss", "")]
    [InlineData("X", "Boss", "Ey}e")]
    [InlineData("X", "Boss", " Eye")]
    public void The_constructor_refuses_a_part_the_syntax_cannot_hold(string property, string alias, string path)
    {
        Should.Throw<ArgumentException>(() => new TokenReference(property, alias, path));
    }

    [Fact]
    public void References_differing_in_any_part_or_case_are_not_equal()
    {
        var reference = new TokenReference("X", "Boss", "Eye");

        reference.ShouldNotBe(new TokenReference("Y", "Boss", "Eye"));
        reference.ShouldNotBe(new TokenReference("X", "boss", "Eye"));
        reference.ShouldNotBe(new TokenReference("X", "Boss", "eye"));
        reference.ShouldNotBe(new TokenReference("Boss", "Eye"));
        reference.Equals(null).ShouldBeFalse();
    }
}

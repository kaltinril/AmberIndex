using System;
using AmberIndex.Reading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// <c>$ref</c> JSON Pointer syntax and the mapping of its reference tokens onto token paths (spec 7.1.2,
/// 7.4.1, 7.4.2, 7.4.6; conformance matrix A06 and A07; object model section 3). Error and kind
/// expectations are member names, because those enums are internal.
/// </summary>
public sealed class JsonPointerTests
{
    [Theory]
    [InlineData("#/colors/blue", "colors", "blue")]
    [InlineData("#/colors/blue/$value", "colors", "blue", "$value")]
    [InlineData("#/colors/blue/$value/components/0", "colors", "blue", "$value", "components", "0")]
    [InlineData("#/brand colors/primary", "brand colors", "primary")]
    [InlineData("#/brand%20colors/primary", "brand%20colors", "primary")]
    [InlineData("#/a~1b/c~0d", "a/b", "c~d")]
    [InlineData("#/~01", "~1")]
    [InlineData("#/~10", "/0")]
    [InlineData("#/~0~1~0", "~/~")]
    [InlineData("#/", "")]
    [InlineData("#/a//b", "a", "", "b")]
    [InlineData("#/a/", "a", "")]
    [InlineData("#/色/青", "色", "青")]
    [InlineData("#/Größe/\U0001F3A8", "Größe", "\U0001F3A8")]
    public void Same_document_pointer_parses_into_decoded_reference_tokens(string reference, params string[] expected)
    {
        JsonPointer.TryParse(reference, out var tokens, out var error).ShouldBeTrue();

        error.ShouldBe(PathSyntaxError.None);
        tokens.ShouldBe(expected);
    }

    [Theory]
    [InlineData("", "Empty")]
    [InlineData("#", "WholeDocumentPointer")]
    [InlineData("#a", "MissingPointerPrefix")]
    [InlineData("#colors/blue", "MissingPointerPrefix")]
    [InlineData("/a", "ExternalReference")]
    [InlineData("/colors/blue/$value", "ExternalReference")]
    [InlineData("other.json#/a", "ExternalReference")]
    [InlineData("other.tokens.json", "ExternalReference")]
    [InlineData("https://example.com/tokens.json#/a", "ExternalReference")]
    [InlineData("colors/blue", "ExternalReference")]
    [InlineData(" #/a", "ExternalReference")]
    [InlineData("#/a~", "InvalidPointerEscape")]
    [InlineData("#/a~2", "InvalidPointerEscape")]
    [InlineData("#/~a", "InvalidPointerEscape")]
    [InlineData("#/ok/b~/c", "InvalidPointerEscape")]
    public void Invalid_pointer_is_rejected_with_its_reason(string reference, string expectedError)
    {
        JsonPointer.TryParse(reference, out var tokens, out var error).ShouldBeFalse();

        error.ToString().ShouldBe(expectedError);
        tokens.ShouldBeEmpty();
    }

    [Fact]
    public void Null_reference_is_a_programmer_error()
    {
        Should.Throw<ArgumentNullException>(() => JsonPointer.TryParse(null!, out _, out _)).ParamName.ShouldBe("reference");
        Should.Throw<ArgumentNullException>(() => JsonPointer.ToTarget(null!)).ParamName.ShouldBe("tokens");
    }

    [Theory]
    [InlineData("#/colors/blue", "Node", "colors.blue")]
    [InlineData("#/brand colors/primary", "Node", "brand colors.primary")]
    [InlineData("#/a~1b", "Node", "a/b")]
    [InlineData("#/opacity/50%", "Node", "opacity.50%")]
    [InlineData("#/color/accent/$root", "Node", "color.accent.$root")]
    [InlineData("#/$root", "Node", "$root")]
    [InlineData("#/色/青", "Node", "色.青")]
    [InlineData("#/colors/blue/$value", "Value", "colors.blue")]
    [InlineData("#/color/accent/$root/$value", "Value", "color.accent.$root")]
    [InlineData("#/colors/blue/$value/components/0", "Value", "colors.blue", "components", "0")]
    [InlineData("#/shadow/$value/0/color/$value", "Value", "shadow", "0", "color", "$value")]
    [InlineData("#/colors/blue/$type", "Metadata", "colors.blue")]
    [InlineData("#/colors/blue/$description", "Metadata", "colors.blue")]
    [InlineData("#/colors/blue/$extensions/com.example", "Metadata", "colors.blue")]
    [InlineData("#/color/accent/$root/$type", "Metadata", "color.accent.$root")]
    [InlineData("#/colors/$type", "Metadata", "colors")]
    [InlineData("#/$type", "Metadata", "")]
    [InlineData("#/$value", "Metadata", "")]
    [InlineData("#/$defs/x", "Metadata", "")]
    [InlineData("#/a/$value/", "Value", "a", "")]
    [InlineData("#/$root/$value", "Value", "$root")]
    [InlineData("#/a/$ref", "Metadata", "a")]
    [InlineData("#/a/$extends", "Metadata", "a")]
    public void Pointer_tokens_map_to_the_token_path_and_value_tail(string reference, string expectedKind, string expectedPath, params string[] expectedTail)
    {
        JsonPointer.TryParse(reference, out var tokens, out _).ShouldBeTrue();

        var target = JsonPointer.ToTarget(tokens);

        target.Kind.ToString().ShouldBe(expectedKind);
        target.Path.Text.ShouldBe(expectedPath);
        target.Tail.ShouldBe(expectedTail);
        target.Error.ShouldBe(PathSyntaxError.None);
    }

    [Theory]
    [InlineData("#/", "EmptySegment", "")]
    [InlineData("#/a//b", "EmptySegment", "a")]
    [InlineData("#/a/", "EmptySegment", "a")]
    [InlineData("#/tok//b", "EmptySegment", "tok")]
    [InlineData("#//$value", "EmptySegment", "")]
    [InlineData("#/a.b", "InvalidCharacter", "")]
    [InlineData("#/tok/x.y", "InvalidCharacter", "tok")]
    [InlineData("#/tok/x.y/$value", "InvalidCharacter", "tok")]
    [InlineData("#/a/{b}/$value", "InvalidCharacter", "a")]
    [InlineData("#/a.b/$type", "InvalidCharacter", "")]
    [InlineData("#/a/$root/b", "MisplacedRoot", "a.$root")]
    [InlineData("#/$root/a", "MisplacedRoot", "$root")]
    public void Pointer_tokens_no_path_can_spell_are_unaddressable_with_their_longest_valid_prefix(string reference, string expectedError, string expectedPrefix)
    {
        JsonPointer.TryParse(reference, out var tokens, out _).ShouldBeTrue();

        var target = JsonPointer.ToTarget(tokens);

        target.Kind.ToString().ShouldBe("Unaddressable");
        target.Error.ToString().ShouldBe(expectedError);
        target.Prefix.Text.ShouldBe(expectedPrefix);
        target.Path.ShouldBe(default(TokenPath));
        target.Tail.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("#/colors/blue")]
    [InlineData("#/colors/blue/$value/components/0")]
    [InlineData("#/colors/blue/$type")]
    public void Addressable_target_has_no_prefix(string reference)
    {
        JsonPointer.TryParse(reference, out var tokens, out _).ShouldBeTrue();

        JsonPointer.ToTarget(tokens).Prefix.ShouldBe(default(TokenPath));
    }

    [Fact]
    public void No_reference_tokens_is_unaddressable()
    {
        var target = JsonPointer.ToTarget(Array.Empty<string>());

        target.Kind.ToString().ShouldBe("Unaddressable");
        target.Error.ShouldBe(PathSyntaxError.Empty);
        target.Prefix.ShouldBe(default(TokenPath));
    }

    [Fact]
    public void Pointer_to_value_and_curly_alias_name_the_same_path()
    {
        // Spec 7.1.2: "#/colors/blue/$value" is equivalent to "{colors.blue}".
        JsonPointer.TryParse("#/colors/blue/$value", out var tokens, out _).ShouldBeTrue();
        TokenPath.TryParseAlias("{colors.blue}", out var alias).ShouldBeTrue();

        JsonPointer.ToTarget(tokens).Path.ShouldBe(alias);
    }
}

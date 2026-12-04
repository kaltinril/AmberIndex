using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// <c>SetTypeAndValue</c> writes a token's <c>$type</c> and <c>$value</c> as one edit, so a type its current value does not
/// fit (a <c>number</c> becoming a <c>dimension</c>) changes in one step: only those two texts change (a <c>$ref</c> member
/// becomes the <c>$value</c>), a refused edit changes nothing, and a token that names the edited one keeps resolving or the
/// edit is refused.
/// </summary>
public sealed class TypeAndValueEditTests
{
    private const string Px16 = "{\"value\": 16, \"unit\": \"px\"}";

    [Theory]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "t", "dimension", Px16, "{\"t\": {\"$type\": \"dimension\", \"$value\": {\"value\": 16, \"unit\": \"px\"}}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 16}}}", "g.t", "dimension", Px16, "{\"g\": {\"$type\": \"number\", \"t\": {\"$type\": \"dimension\", \"$value\": {\"value\": 16, \"unit\": \"px\"}}}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$type\": \"dimension\", \"$value\": {\"value\": 16, \"unit\": \"px\"}}}}", "g.t", null, "16", "{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 16}}}")]
    [InlineData("{\"t\": {\"$value\": 16, \"$type\": \"number\"}}", "t", "dimension", Px16, "{\"t\": {\"$value\": {\"value\": 16, \"unit\": \"px\"}, \"$type\": \"dimension\"}}")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$value\": \"{a}\"}}", "b", "number", "1", "{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$type\": \"number\", \"$ref\": \"#/a\"}}", "r", "number", "1", "{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$ref\": \"#/a\"}}", "r", "number", "1", "{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$type\": \"number\", \"$value\": 1}}")]
    public void The_type_and_the_value_change_together(string json, string path, string? type, string value, string expected)
    {
        var document = TokenDocument.Load(json);

        document.SetTypeAndValue(path, type, value).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Fact]
    public void Line_endings_indentation_and_comments_around_the_edit_are_kept()
    {
        var document = TokenDocument.Load("{\r\n  // tuning\r\n  \"t\": {\r\n    \"$type\": \"number\", /* walk */\r\n    \"$value\": 16 // px\r\n  }\r\n}\r\n");

        document.SetTypeAndValue("t", "dimension", Px16).Error.ShouldBeNull();

        document.ToString().ShouldBe("{\r\n  // tuning\r\n  \"t\": {\r\n    \"$type\": \"dimension\", /* walk */\r\n    \"$value\": {\"value\": 16, \"unit\": \"px\"} // px\r\n  }\r\n}\r\n");
    }

    [Fact]
    public void A_new_type_member_is_written_like_its_neighbours()
    {
        var document = TokenDocument.Load("{\r\n  \"g\": {\r\n    \"$type\": \"number\",\r\n    \"t\": {\r\n      \"$value\": 16\r\n    }\r\n  }\r\n}\r\n");

        document.SetTypeAndValue("g.t", "dimension", Px16).Error.ShouldBeNull();

        document.ToString().ShouldBe("{\r\n  \"g\": {\r\n    \"$type\": \"number\",\r\n    \"t\": {\r\n      \"$type\": \"dimension\",\r\n      \"$value\": {\"value\": 16, \"unit\": \"px\"}\r\n    }\r\n  }\r\n}\r\n");
    }

    [Fact]
    public void A_value_on_several_lines_is_indented_as_the_raw_value_edit_indents_it()
    {
        var multiline = "{\n  \"value\": 16,\n  \"unit\": \"px\"\n}";
        var expected = TokenDocument.Load("{\r\n  \"t\": {\r\n    \"$type\": \"dimension\",\r\n    \"$value\": {\"value\": 1, \"unit\": \"px\"}\r\n  }\r\n}\r\n");
        expected.SetRawValue("t", multiline).Error.ShouldBeNull();
        var document = TokenDocument.Load("{\r\n  \"t\": {\r\n    \"$type\": \"number\",\r\n    \"$value\": 16\r\n  }\r\n}\r\n");

        document.SetTypeAndValue("t", "dimension", multiline).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected.ToString());
    }

    [Fact]
    public void The_same_type_and_value_change_nothing()
    {
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 16}}");
        var version = document.Version;

        document.SetTypeAndValue("t", "number", "16").Error.ShouldBeNull();

        document.Version.ShouldBe(version);
        document.ToString().ShouldBe("{\"t\": {\"$type\": \"number\", \"$value\": 16}}");
    }

    [Fact]
    public void A_token_that_names_the_edited_one_without_a_type_of_its_own_follows_the_new_type()
    {
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 16}, \"r\": {\"$value\": \"{t}\"}}");
        var set = new TokenSet();
        set.AddLayer(document);

        document.SetTypeAndValue("t", "dimension", Px16).Error.ShouldBeNull();

        set.TryGetDimension("r", out var size).ShouldBeTrue();
        size.ShouldBe(new TokenDimension(16, TokenDimensionUnit.Px));
    }

    [Theory]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}, \"r\": {\"$type\": \"number\", \"$value\": \"{t}\"}}", "t", "dimension", Px16, TokenErrorKind.TypeMismatch)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "t", "dimension", "16", TokenErrorKind.TypeMismatch)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "t", "number", "{", TokenErrorKind.MalformedJson)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "t", " ", "16", TokenErrorKind.InvalidPropertyValue)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "nope", "number", "1", TokenErrorKind.PathNotFound)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 16}}}", "g", "number", "1", TokenErrorKind.PathNotFound)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$type\": \"number\", \"$value\": 16}}", "t", "dimension", Px16, TokenErrorKind.DuplicateKey)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "t", null, "16", TokenErrorKind.MissingType)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 16}}", "t", "number", "\"{missing}\"", TokenErrorKind.MissingAliasTarget)]
    public void An_edit_that_would_break_a_token_is_refused_and_changes_nothing(string json, string path, string? type, string value, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetTypeAndValue(path, type, value), kind);
    }

    [Fact]
    public void A_type_with_an_unpaired_surrogate_is_refused()
    {
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 16}}");

        EditAssert.Refused(document, d => d.SetTypeAndValue("t", "x" + '\ud800', "16"), TokenErrorKind.InvalidUtf8);
    }

    [Fact]
    public void An_applied_edit_is_one_version()
    {
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 16}}");
        var version = document.Version;

        document.SetTypeAndValue("t", "dimension", Px16).Error.ShouldBeNull();

        document.Version.ShouldBe(version + 1);
    }
}

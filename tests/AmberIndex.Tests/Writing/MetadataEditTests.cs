using System;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// F03.8 metadata edits (accepted by default, 2026-11-30): <c>SetType</c> sets, changes or removes the <c>$type</c> of a
/// token or group, and is refused when the new type leaves a token, the edited one or one under the group, without a
/// valid value or type; <c>SetDeprecated</c> sets <c>$deprecated</c> to <see langword="true"/> or a reason, or removes it.
/// Each changes only the text it affects, and <c>$extensions</c> is never altered.
/// </summary>
public sealed class MetadataEditTests
{
    [Theory]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", "fontWeight", "{\"t\": {\"$type\": \"fontWeight\", \"$value\": 1}}")]
    [InlineData("{\"t\": {\"$value\": 1}}", "t", "number", "{\"t\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$type\": \"number\", \"$value\": 1}}}", "g.t", null, "{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 1}}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}}}", "g", "fontWeight", "{\"g\": {\"$type\": \"fontWeight\", \"a\": {\"$value\": 1}}}")]
    [InlineData("{\"g\": {\"a\": {\"$type\": \"number\", \"$value\": 1}}}", "g", "number", "{\"g\": {\"$type\": \"number\", \"a\": {\"$type\": \"number\", \"$value\": 1}}}")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}}", "", "number", "{\"$type\": \"number\", \"a\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", "number", "{\"t\": {\"$type\": \"number\", \"$value\": 1}}")]
    public void SetType_sets_changes_and_removes_a_type(string json, string path, string? type, string expected)
    {
        var document = TokenDocument.Load(json);

        document.SetType(path, type).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    // A type change re-validates every token it types: the edited token, or each token under the group that has no type
    // of its own; one left without a valid value or type refuses the edit.
    [Theory]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", "dimension", TokenErrorKind.TypeMismatch)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}}}", "g", "dimension", TokenErrorKind.TypeMismatch)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", null, TokenErrorKind.MissingType)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"a\": {\"$value\": 1}}}", "g", null, TokenErrorKind.MissingType)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", "", TokenErrorKind.InvalidPropertyValue)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "nope", "number", TokenErrorKind.PathNotFound)]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$type\": \"number\", \"$value\": 1}}", "t", "fontWeight", TokenErrorKind.DuplicateKey)]
    public void SetType_that_would_break_a_token_is_refused(string json, string path, string? type, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetType(path, type), kind);
    }

    [Fact]
    public void SetType_with_an_unpaired_surrogate_is_refused()
    {
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetType("t", "x" + '\ud800'), TokenErrorKind.InvalidUtf8);
    }

    // Lenient files may use a type the format does not define (kept raw, an UnknownType warning); Strict makes that an
    // error, so there the edit is refused.
    [Fact]
    public void SetType_to_a_type_outside_the_format_is_a_warning_and_refused_under_Strict()
    {
        const string Json = "{\"t\": {\"$type\": \"number\", \"$value\": 1}}";
        var lenient = TokenDocument.Load(Json);
        var strict = TokenDocument.Load(Json, new TokenLoadOptions { Strict = true });

        lenient.SetType("t", "boolean").Error.ShouldBeNull();
        EditAssert.Refused(strict, d => d.SetType("t", "boolean"), TokenErrorKind.UnknownType);
    }

    [Theory]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", true, null, "{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$deprecated\": true}}")]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", true, "Use \"u\".", "{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$deprecated\": \"Use \\\"u\\\".\"}}")]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$deprecated\": true}}", "t", true, "Gone.", "{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$deprecated\": \"Gone.\"}}")]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$deprecated\": \"Gone.\"}}", "t", false, null, "{\"t\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", "t", false, null, "{\"t\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("{\"g\": {\"a\": {\"$type\": \"number\", \"$value\": 1}}}", "g", true, null, "{\"g\": {\"$deprecated\": true, \"a\": {\"$type\": \"number\", \"$value\": 1}}}")]
    public void SetDeprecated_sets_and_removes_the_deprecation(string json, string path, bool deprecated, string? reason, string expected)
    {
        var document = TokenDocument.Load(json);

        document.SetDeprecated(path, deprecated, reason).Error.ShouldBeNull();

        document.ToString().ShouldBe(expected);
    }

    [Fact]
    public void SetDeprecated_refuses_a_missing_path_and_rejects_a_reason_without_deprecation()
    {
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetDeprecated("nope", true, null), TokenErrorKind.PathNotFound);
        Should.Throw<ArgumentException>(() => document.SetDeprecated("t", false, "reason"));
        Should.Throw<ArgumentNullException>(() => document.SetDeprecated(null!, true, null));
        Should.Throw<ArgumentNullException>(() => document.SetType(null!, "number"));
    }

    // $extensions is tool data: no metadata edit touches it.
    [Fact]
    public void Metadata_edits_leave_extensions_byte_for_byte()
    {
        const string Extensions = "\"$extensions\": {\"com.tool\": {\"$type\": \"x\", \"$deprecated\": 1}}";
        var document = TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 1, " + Extensions + "}}");

        document.SetType("t", "fontWeight").Error.ShouldBeNull();
        document.SetDeprecated("t", true, "Old.").Error.ShouldBeNull();
        document.SetDeprecated("t", false, null).Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"t\": {\"$type\": \"fontWeight\", \"$value\": 1, " + Extensions + "}}");
    }
}

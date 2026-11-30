using System;
using System.Linq;
using AmberIndex.Resolving;
using AmberIndex.Tests.Resolution;
using Shouldly;
using Xunit;
using static AmberIndex.TokenErrorSeverity;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// The error kinds of type determination (T02.3.1, T02.3.3): <see cref="TokenErrorKind.MissingType"/> (spec 5.2.2, 8;
/// never guessed), <see cref="TokenErrorKind.UnknownType"/> (conformance matrix A29, D-06) and a non-string
/// <c>$type</c> (<see cref="TokenErrorKind.InvalidPropertyValue"/>, spec 5.2.2, A21), each with its path, position and
/// severity in lenient and <c>Strict</c> modes.
/// </summary>
public sealed class TypeErrorKindTests
{
    [Fact]
    public void Spec_5_2_2_TokenWithoutTypeIsReported()
    {
        const string Json = "{\"g\": {\"$description\": \"no type\", \"x\": {\"$value\": {}}}}";

        ShouldResolveWith(Json, (TokenErrorKind.MissingType, Error, Error, "g.x", Column(Json, "\"x\"")));
    }

    // Spec 5.2.2: "Tools MUST NOT attempt to guess the type of a token by inspecting the contents of its value."
    [Fact]
    public void Spec_5_2_2_NumberLikeValueWithoutTypeIsNotGuessed()
    {
        const string Json = "{\"speed\": {\"$value\": 140}}";

        var resolved = ShouldResolveWith(Json, (TokenErrorKind.MissingType, Error, Error, "speed", Column(Json, "\"speed\"")));
        resolved.TryGet("speed", out var token).ShouldBeTrue();
        token.Type.ShouldBeNull();
        token.TypeSource.ShouldBe(TypeSource.None);
    }

    // A21: a $type that is not a string is reported once, where it is written, and leaves the token without a type.
    [Fact]
    public void Spec_5_2_2_NonStringTypeIsReported()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": 5}}";

        var document = TokenDocument.Load(Json);
        document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe([(TokenErrorKind.InvalidPropertyValue, Error, "t", 1, Column(Json, "5}"))]);
        TreeErrorKindTests.PathsShouldBeAddressable(document);

        var resolved = ShouldResolveWith(Json);
        resolved.TryGet("t", out var token).ShouldBeTrue();
        token.Type.ShouldBeNull();
    }

    // The nearest $type decides; when it is not a string, the token has no type, never the type of a group further up.
    [Fact]
    public void Group_type_that_is_not_a_string_leaves_its_tokens_without_a_type()
    {
        const string Json = "{\"$type\": \"number\", \"g\": {\"$type\": [\"number\"], \"t\": {\"$value\": 1}}}";

        TokenDocument.Load(Json).Errors.Select(e => (e.Kind, e.Path, e.Column))
            .ShouldBe([(TokenErrorKind.InvalidPropertyValue, "g", Column(Json, "[\"number\"]"))]);
        var resolved = ShouldResolveWith(Json, (TokenErrorKind.MissingType, Error, Error, "g.t", Column(Json, "\"t\"")));
        resolved.Errors[0].Message.ShouldContain("'g'", Case.Sensitive);
    }

    [Theory]
    [InlineData("boolean", "true")]
    [InlineData("string", "\"caf\\u00e9 \\\"x\\\"\"")]
    [InlineData("vendor.thing", "{\"a\": [1, 2]}")]
    [InlineData("Number", "1")]
    public void Spec_8_NonStandardTypeKeptRawWithWarning_and_RejectedUnderStrict(string type, string value)
    {
        var json = "{\"t\": {\"$value\": " + value + ", \"$type\": \"" + type + "\"}}";

        var resolved = ShouldResolveWith(json, (TokenErrorKind.UnknownType, Warning, Error, "t", Column(json, "\"" + type + "\"")));
        resolved.TryGet("t", out var token).ShouldBeTrue();
        token.Type.ShouldBe(type);
        token.TypeSource.ShouldBe(TypeSource.Explicit);
        token.Node.RawValue!.Value.GetRawText().ShouldBe(value);
        TokenDocument.Load(json, new TokenLoadOptions { Strict = true }).Errors.ShouldBeEmpty();
    }

    // A29 reports per token: each token a non-standard group $type reaches, at the $type that names it.
    [Fact]
    public void Inherited_non_standard_type_is_reported_at_each_token()
    {
        const string Json = "{\"flags\": {\"$type\": \"boolean\", \"a\": {\"$value\": true}, \"b\": {\"$value\": false}}}";
        var column = Column(Json, "\"boolean\"");

        var resolved = ShouldResolveWith(Json,
            (TokenErrorKind.UnknownType, Warning, Error, "flags.a", column),
            (TokenErrorKind.UnknownType, Warning, Error, "flags.b", column));
        resolved.Tokens.Select(t => t.Type).ShouldBe(["boolean", "boolean"]);
    }

    // An alias names no type of its own; its target's type is reported once, at the target.
    [Fact]
    public void Alias_to_a_non_standard_token_is_reported_only_at_the_target()
    {
        const string Json = "{\"on\": {\"$value\": true, \"$type\": \"boolean\"}, \"alias\": {\"$value\": \"{on}\"}}";

        var resolved = ShouldResolveWith(Json, (TokenErrorKind.UnknownType, Warning, Error, "on", Column(Json, "\"boolean\"")));
        resolved.TryGet("alias", out var alias).ShouldBeTrue();
        alias.Type.ShouldBe("boolean");
    }

    private static int Column(string json, string text)
    {
        var index = json.IndexOf(text, StringComparison.Ordinal);
        index.ShouldBeGreaterThanOrEqualTo(0, text);
        return index + 1;
    }

    // The exact resolution errors in both modes; Strict changes severity only, never the types.
    private static ResolvedTokens ShouldResolveWith(
        string json, params (TokenErrorKind Kind, TokenErrorSeverity Lenient, TokenErrorSeverity Strict, string Path, int Column)[] expected)
    {
        var lenient = TypeDeterminationTests.Resolve(json);
        var strict = TypeDeterminationTests.Resolve(json, strict: true);

        lenient.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe(expected.Select(e => (e.Kind, e.Lenient, (string?)e.Path, 1, e.Column)), "lenient");
        strict.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column))
            .ShouldBe(expected.Select(e => (e.Kind, e.Strict, (string?)e.Path, 1, e.Column)), "Strict");
        strict.Tokens.Select(t => (t.Path, t.Type, t.TypeSource)).ShouldBe(lenient.Tokens.Select(t => (t.Path, t.Type, t.TypeSource)));
        foreach (var error in lenient.Errors)
        {
            error.Message.ShouldNotBeNullOrWhiteSpace();
        }

        return lenient;
    }
}

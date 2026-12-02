using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// F02.9: every problem is collected, not first-fail, each with a stable kind, the token path, the layer and a 1-based
/// line and column in UTF-16 code units (owner question 27); an error blocks only the token it names, and a token that
/// depends on a broken one says so. Every <see cref="TokenErrorKind"/> is asserted here by path and kind.
/// </summary>
public sealed class ErrorReportingTests
{
    // T02.9.1: five independent problems, one after non-ASCII text on its line ("é" and "𝄞" are 2 and 4 UTF-8 bytes but 1
    // and 2 UTF-16 code units, so a byte count would put the column 3 too far right).
    [Fact]
    public void Five_independent_problems_are_all_reported_with_their_positions()
    {
        const string Json = "{\n"
            + "  \"$type\": \"number\",\n"
            + "  \"ok\": {\"$value\": 1},\n"
            + "  \"bad\": {\"$value\": \"x\"},\n"
            + "  \"dup\": {\"$value\": 1, \"$value\": 2},\n"
            + "  \"note\": {\"$description\": \"é𝄞\", \"$value\": \"{missing}\"},\n"
            + "  \"loop\": {\"$value\": \"{loop}\"},\n"
            + "  \"u\": {\"$type\": \"vendor\", \"$value\": 1},\n"
            + "  \"fine\": {\"$value\": \"{ok}\"}\n"
            + "}";
        var document = TokenDocument.Load(Json);
        var set = new TokenSet();
        set.AddLayer(document);

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.TypeMismatch, (string?)"bad", (int?)0, 4, 21),
            (TokenErrorKind.DuplicateKey, "dup", 0, 5, 24),
            (TokenErrorKind.MissingAliasTarget, "note", 0, 6, 45),
            (TokenErrorKind.CircularAlias, "loop", 0, 7, 22),
            (TokenErrorKind.UnknownType, "u", 0, 8, 18),
        ]);
        set.GetDouble("ok").ShouldBe(1);
        set.GetDouble("dup").ShouldBe(2);
        set.GetDouble("fine").ShouldBe(1);
    }

    // T02.9.1: an error in one token does not stop the others, and a token depending on a broken one reports it.
    [Fact]
    public void A_dependent_of_a_broken_token_reports_a_dependent_error()
    {
        var set = Set("""{"$type": "number", "a": {"$value": "x"}, "b": {"$value": "{a}"}, "c": {"$value": 3}}""");

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe(
            [(TokenErrorKind.TypeMismatch, (string?)"a"), (TokenErrorKind.DependsOnBrokenToken, "b")]);
        set.Errors[1].Message.ShouldContain("'a'", Case.Sensitive);
        set.GetDouble("c").ShouldBe(3);
    }

    public static TheoryData<TokenErrorKind> Kinds()
    {
        var kinds = new TheoryData<TokenErrorKind>();
        foreach (TokenErrorKind kind in Enum.GetValues(typeof(TokenErrorKind)))
        {
            kinds.Add(kind);
        }

        return kinds;
    }

    // T02.9.2: every kind, by path and kind. A kind added to the enum without an entry in Input fails here.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_error_kind_is_reported_by_path_and_kind(TokenErrorKind kind)
    {
        var (errors, path) = Input(kind);

        errors.ShouldContain(e => e.Kind == kind && e.Path == path, $"{kind} at {path ?? "null"}: {string.Join("; ", errors.Select(e => e.Kind + " " + e.Path))}");
    }

    // T02.9.2, API draft 1.6: value equality over every member, the document by reference, so Phase 07 can tell whether
    // the list changed.
    [Fact]
    public void Errors_have_value_equality()
    {
        var loaded = TokenDocument.Load("{\"a\": 1}").Errors.Single();
        var reloaded = TokenDocument.Load("{\"a\": 1}").Errors.Single();

        loaded.Equals(reloaded).ShouldBeTrue();
        loaded.Equals((object)reloaded).ShouldBeTrue();
        loaded.GetHashCode().ShouldBe(reloaded.GetHashCode());
        loaded.Equals(TokenDocument.Load("{\"b\": 1}").Errors.Single()).ShouldBeFalse("another path");
        loaded.Equals(TokenDocument.Load("{\n\"a\": 1}").Errors.Single()).ShouldBeFalse("another line");
        loaded.Equals(TokenDocument.Load("{\"a\": 1}", new TokenLoadOptions { Strict = true }).Errors.Single()).ShouldBeFalse("another severity");
        loaded.Equals(null).ShouldBeFalse();

        var document = TokenDocument.Load("""{"t": {"$value": 1}}""");
        var set = Set(document);
        set.Errors.Single().Equals(set.Errors.Single()).ShouldBeTrue();
        set.Errors.Single().Equals(Set("""{"t": {"$value": 1}}""").Errors.Single()).ShouldBeFalse("another document");

        var layered = new TokenSet();
        layered.AddLayer(TokenDocument.Load("{\"a\": 1}"));
        layered.Errors.Single().Equals(loaded).ShouldBeFalse("in a set, with a layer and a document");
    }

    // API draft 1.6: ToString names the kind from a switch (never Enum.ToString, OM 5), the severity, path and position.
    [Fact]
    public void ToString_names_kind_severity_path_and_position()
    {
        var set = Set("{\n  \"t\": {\"$value\": 1}}");

        set.Errors.Single().ToString().ShouldBe(
            "MissingType (Error) at 't', line 2, column 3, layer 0: " + set.Errors.Single().Message);
        TokenDocument.Load("{\"a\": ").Errors.Single().ToString().ShouldStartWith("MalformedJson (Error) at the document, line 1, column 7: ");
        TokenDocument.Load("{\"c\": 1}").Errors.Single().ToString().ShouldStartWith("InvalidMember (Warning) at the root group, line 1, column 2: ");
        TokenDocument.Load("").Errors.Single().ToString().ShouldStartWith("MissingRootValue (Error) at the document: ");
    }

    // ToString never throws, so a kind value from a newer build than the switch knows prints as its number.
    [Fact]
    public void ToString_prints_an_unknown_kind_as_its_number() =>
        new TokenError((TokenErrorKind)999, TokenErrorSeverity.Error, "t", "m", line: 1, column: 2).ToString()
            .ShouldBe("999 (Error) at 't', line 1, column 2: m");

    [Fact]
    public void ToString_prints_a_negative_kind_as_its_number() =>
        new TokenError((TokenErrorKind)(-1), TokenErrorSeverity.Error, "t", "m", line: 1, column: 2).ToString()
            .ShouldBe("-1 (Error) at 't', line 1, column 2: m");

    // The names come from a table, never Enum.ToString (trimming and AOT may remove its metadata); here, where reflection
    // is fine, every kind's name must be its member name.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_kind_is_named_as_its_member(TokenErrorKind kind) =>
        TokenErrorNames.Of(kind).ShouldBe(kind.ToString());

    // API draft 1.1: Options is a private copy, so changing it does not change the document's mode.
    [Fact]
    public void Options_is_a_copy_of_the_load_options()
    {
        var options = new TokenLoadOptions { Strict = true };
        var document = TokenDocument.Load("{}", options);
        options.Strict = false;

        document.Options.Strict.ShouldBeTrue();
        document.Options.Strict = false;
        document.Options.Strict.ShouldBeTrue();
        TokenDocument.Load("{}").Options.Strict.ShouldBeFalse();
    }

    private static (IReadOnlyList<TokenError> Errors, string? Path) Input(TokenErrorKind kind)
    {
        switch (kind)
        {
            case TokenErrorKind.MalformedJson: return (Errors("{\"a\": "), null);
            case TokenErrorKind.MissingRootValue: return (Errors(""), null);
            case TokenErrorKind.InvalidUtf8: return (Errors("""{"t": {"$type": "number", "$value": 1, "$description": "\ud800"}}"""), "t");
            case TokenErrorKind.UnsupportedEncoding: return (TokenDocument.Load(new byte[] { 0xFF, 0xFE, 0x7B, 0x00, 0x7D, 0x00 }).Errors, null);
            case TokenErrorKind.StrictJsonViolation: return (Errors("""{"t": {"$type": "number", "$value": 1 /* c */}}""", strict: true), "t");
            case TokenErrorKind.NestingTooDeep: return (Errors("{\"a\": " + new string('[', 64) + new string(']', 64) + "}"), null);
            case TokenErrorKind.DuplicateKey: return (Errors("""{"t": {"$type": "number", "$value": 1, "$value": 2}}"""), "t");
            case TokenErrorKind.InvalidName: return (Errors("""{"g": {"a.b": {"$type": "number", "$value": 1}}}"""), "g");
            case TokenErrorKind.CaseOnlyNameCollision: return (Errors("""{"$type": "number", "a": {"$value": 1}, "A": {"$value": 2}}"""), "");
            case TokenErrorKind.EmptyName: return (Errors("""{"g": {"": {"$type": "number", "$value": 1}}}"""), "g");
            case TokenErrorKind.ValueAndChildren: return (Errors("""{"t": {"$type": "number", "$value": 1, "c": {"$value": 2}}}"""), "t");
            case TokenErrorKind.InvalidRootToken: return (Errors("""{"accent": {"$root": {"$type": "number"}}}"""), "accent.$root");
            case TokenErrorKind.IncompleteToken: return (Errors("""{"t": {"$type": "number"}}"""), "t");
            case TokenErrorKind.InvalidMember: return (Errors("""{"t": {"$type": "number", "$value": 1}, "c": 1}"""), "");
            case TokenErrorKind.UnknownProperty: return (Errors("""{"t": {"$type": "number", "$value": 1, "$foo": 1}}"""), "t");
            case TokenErrorKind.InvalidPropertyValue: return (Errors("""{"t": {"$type": "number", "$value": 1, "$description": 1}}"""), "t");
            case TokenErrorKind.MissingType: return (Errors("""{"t": {"$value": 1}}"""), "t");
            case TokenErrorKind.UnknownType: return (Errors("""{"t": {"$type": "vendor", "$value": 1}}"""), "t");
            case TokenErrorKind.TypeMismatch: return (Errors("""{"t": {"$type": "number", "$value": "x"}}"""), "t");
            case TokenErrorKind.NumberOutOfRange: return (Errors("""{"t": {"$type": "number", "$value": 1e400}}"""), "t");
            case TokenErrorKind.InvalidAliasSyntax: return (Errors("""{"t": {"$type": "number", "$value": "{a..b}"}}"""), "t");
            case TokenErrorKind.MissingAliasTarget: return (Errors("""{"t": {"$type": "number", "$value": "{nope}"}}"""), "t");
            case TokenErrorKind.AliasToGroup: return (Errors("""{"g": {"x": {"$type": "number", "$value": 1}}, "t": {"$value": "{g}"}}"""), "t");
            case TokenErrorKind.CircularAlias: return (Errors("""{"$type": "number", "t": {"$value": "{u}"}, "u": {"$value": "{t}"}}"""), "t");
            case TokenErrorKind.InvalidPointer: return (Errors("""{"t": {"$ref": "#/a~2"}}"""), "t");
            case TokenErrorKind.PointerTargetNotToken: return (Errors("""{"g": {"x": {"$type": "number", "$value": 1}}, "t": {"$ref": "#/g"}}"""), "t");
            case TokenErrorKind.RefAndValue: return (Errors("""{"t": {"$type": "number", "$value": 1, "$ref": "#/x"}}"""), "t");
            case TokenErrorKind.MissingPointerTarget: return (Errors("""{"t": {"$ref": "#/nope"}}"""), "t");
            case TokenErrorKind.ExternalReference: return (Errors("""{"t": {"$ref": "other.json#/a"}}"""), "t");
            case TokenErrorKind.MissingExtendsTarget: return (Errors("""{"g": {"$extends": "{nope}"}}"""), "g");
            case TokenErrorKind.ExtendsTargetNotGroup: return (Errors("""{"x": {"$type": "number", "$value": 1}, "g": {"$extends": "{x}"}}"""), "g");
            case TokenErrorKind.CircularExtends: return (Errors("""{"g": {"$extends": "{g}"}}"""), "g");
            case TokenErrorKind.ExtendsTooLarge: return (Errors(Doubling()), null);
            case TokenErrorKind.DependsOnBrokenToken: return (Errors("""{"$type": "number", "a": {"$value": "x"}, "t": {"$value": "{a}"}}"""), "t");
            case TokenErrorKind.PathNotFound:
                var refused = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}}""").SetValue("nope", 1).Error;
                return (refused is null ? [] : [refused], "nope");
            case TokenErrorKind.UnknownUnit: return (Errors("""{"t": {"$type": "dimension", "$value": {"value": 1, "unit": "em"}}}"""), "t");
            case TokenErrorKind.UnknownColorSpace: return (Errors("""{"t": {"$type": "color", "$value": {"colorSpace": "cmyk", "components": [0, 0, 0, 1]}}}"""), "t");
            case TokenErrorKind.InvalidColorHex: return (Errors("""{"t": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0], "hex": "#f00"}}}"""), "t");
            case TokenErrorKind.ReadFailed:
                var unreadable = Set("""{"t": {"$type": "number", "$value": 1}}""");
                unreadable.Reload(0, new ThrowingStream());
                return (unreadable.Errors, null);
            case TokenErrorKind.ConversionFailed:
                var converted = Set("""{"t": {"$type": "number", "$value": 1}}""");
                converted.Int32("t");
                converted.Reload(0, """{"t": {"$type": "number", "$value": 1.5}}""");
                return (converted.Errors, "t");
            case TokenErrorKind.FileTooLarge:
                return (Set(TokenDocument.Load("{\"t\": {\"$type\": \"number\", \"$value\": 1}}", new TokenLoadOptions { MaxFileSize = 10 })).Errors, null);
            case TokenErrorKind.AliasChainTooLong:
                return (Set(TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$value\": \"{a}\"}, \"t\": {\"$value\": \"{b}\"}}", new TokenLoadOptions { MaxAliasChainLength = 1 })).Errors, "t");
            case TokenErrorKind.LegacyValueForm: return (Errors("""{"t": {"$type": "dimension", "$value": "16px"}}"""), "t");
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Add an input for this kind.");
        }
    }

    // Groups that extend groups holding extending groups double the merge per level (ExtendsTooLarge).
    private static string Doubling()
    {
        var json = new StringBuilder("{\"$type\": \"number\", \"l0\": {\"t\": {\"$value\": 1}}");
        for (var level = 1; level <= 40; level++)
        {
            json.Append(", \"l").Append(level).Append("\": {\"a\": {\"$extends\": \"{l").Append(level - 1)
                .Append("}\"}, \"b\": {\"$extends\": \"{l").Append(level - 1).Append("}\"}}");
        }

        return json.Append('}').ToString();
    }

    private static IReadOnlyList<TokenError> Errors(string json, bool strict = false) =>
        Set(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict })).Errors;

    private static TokenSet Set(string json) => Set(TokenDocument.Load(json));

    private static TokenSet Set(TokenDocument document)
    {
        var set = new TokenSet();
        set.AddLayer(document);
        return set;
    }

    private sealed class ThrowingStream : System.IO.Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw new System.IO.IOException("Locked.");

        public override void Flush()
        {
        }

        public override long Seek(long offset, System.IO.SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

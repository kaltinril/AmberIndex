using System;
using System.IO;
using System.Linq;
using System.Text;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Conformance;

/// <summary>
/// T02.10.1: one test per conformance matrix row Phase 02 owns that no earlier test already proves, each named after the
/// spec section and the row's proposed test (plan/done/phase-01-appendix/dtcg-conformance-matrix.md). Rows whose
/// proposed test is a Phase 03 rename (5.1.1-2, 5.2.4-2, 9-1) get the reading side here under its own name; the rename
/// test is F03.7's.
/// </summary>
public sealed class FormatMatrixTests
{
    // 4-1
    [Fact]
    public void Spec_4_MalformedJsonIsReported() =>
        TokenDocument.Load("{\"a\": ").Errors.Select(e => (e.Kind, e.Severity, e.Path))
            .ShouldBe([(TokenErrorKind.MalformedJson, TokenErrorSeverity.Error, (string?)null)]);

    private const string Commented = "{\n  // line\n  \"t\": {\"$type\": \"number\", \"$value\": 1, /* block */},\n}\n";

    [Fact]
    public void Spec_4_CommentsAndTrailingCommasRoundTrip()
    {
        var document = TokenDocument.Load(Commented);

        document.Errors.ShouldBeEmpty();
        document.ToString().ShouldBe(Commented);
        Set(document).GetDouble("t").ShouldBe(1);
    }

    [Fact]
    public void Spec_4_CommentsRejectedUnderStrict()
    {
        var document = TokenDocument.Load(Commented, new TokenLoadOptions { Strict = true });

        document.Errors.Count.ShouldBe(4);
        document.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.StrictJsonViolation && e.Severity == TokenErrorSeverity.Error);
        document.ToString().ShouldBe(Commented);
    }

    // 4.1-4: a string, bytes or a stream, never a media type or a file name.
    [Fact]
    public void Spec_4_1_LoadDoesNotDependOnMediaTypeOrName()
    {
        const string Json = """{"t": {"$type": "number", "$value": 1}}""";
        var bytes = Encoding.UTF8.GetBytes(Json);
        using var stream = new MemoryStream(bytes);

        foreach (var document in new[] { TokenDocument.Load(Json), TokenDocument.Load(bytes), TokenDocument.Load(stream) })
        {
            document.Errors.ShouldBeEmpty();
            document.ToUtf8Bytes().ShouldBe(bytes);
            Set(document).GetDouble("t").ShouldBe(1);
        }
    }

    // 5.1-1
    [Fact]
    public void Spec_5_1_ObjectWithValueIsToken()
    {
        Set("""{"t": {"$type": "number", "$value": 1}}""").TryGetInfo("t", out var info).ShouldBeTrue();
        info!.IsGroup.ShouldBeFalse();
    }

    // 5.1-2
    [Fact]
    public void Spec_5_1_InvalidStringInNameIsReported() =>
        TokenDocument.Load("{\"a\\q\": {\"$type\": \"number\", \"$value\": 1}}").Errors.Single().Kind.ShouldBe(TokenErrorKind.MalformedJson);

    [Fact]
    public void Spec_5_1_EscapedNameRoundTrips()
    {
        const string Json = "{\"a\\u0020b\": {\"$type\": \"number\", \"$value\": 1}}";
        var document = TokenDocument.Load(Json);

        document.ToString().ShouldBe(Json);
        Set(document).GetDouble("a b").ShouldBe(1);
    }

    // 5.1-5 (A08)
    private const string CaseOnly = """{"$type": "number", "a": {"$value": 1}, "A": {"$value": 2}}""";

    [Fact]
    public void Spec_5_1_CaseOnlyNamesRaiseWarning()
    {
        var set = Set(CaseOnly);

        set.Errors.Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.CaseOnlyNameCollision, TokenErrorSeverity.Warning)]);
        (set.GetDouble("a"), set.GetDouble("A")).ShouldBe((1d, 2d));
    }

    [Fact]
    public void Spec_5_1_CaseOnlyNamesAllowedUnderStrict() =>
        Set(TokenDocument.Load(CaseOnly, new TokenLoadOptions { Strict = true })).Errors
            .Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.CaseOnlyNameCollision, TokenErrorSeverity.Warning)]);

    // 5.1.1-1 (A09)
    [Fact]
    public void Spec_5_1_1_UnknownDollarMemberRoundTrips()
    {
        const string Json = """{"t": {"$type": "number", "$value": 1, "$foo": {"x": [1, 2]}}}""";
        var document = TokenDocument.Load(Json);

        document.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.UnknownProperty, TokenErrorSeverity.Warning, (string?)"t")]);
        document.ToString().ShouldBe(Json);
        document.GetExtraMembers("t").Single().Name.ShouldBe("$foo");
        TokenDocument.Load(Json, new TokenLoadOptions { Strict = true }).Errors.Single().Severity.ShouldBe(TokenErrorSeverity.Error);
    }

    // 5.1.1-2, the reading side; refusing a rename to such a name is F03.7's Spec_5_1_1_RenameToNameWithPeriodIsRefused.
    [Fact]
    public void Spec_5_1_1_NameWithReservedCharacterIsReportedAndKept()
    {
        const string Json = """{"g": {"a.b": {"$type": "number", "$value": 1}}}""";
        var set = Set(Json);

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.InvalidName, (string?)"g")]);
        set.Layers[0].ToString().ShouldBe(Json);
        set.TryGetInfo("g.a.b", out _).ShouldBeFalse();
    }

    // 5.2.1-1
    [Fact]
    public void Spec_5_2_1_DescriptionIsExposed()
    {
        Set("""{"t": {"$type": "number", "$value": 1, "$description": "Speed in px/s"}}""").TryGetInfo("t", out var info).ShouldBeTrue();
        info!.Description.ShouldBe("Speed in px/s");
    }

    // 5.2.1-6 (A21)
    [Fact]
    public void Spec_5_2_1_NonStringDescriptionIsReported()
    {
        var set = Set("""{"t": {"$type": "number", "$value": 1, "$description": 5}}""");

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.InvalidPropertyValue, (string?)"t")]);
        set.GetDouble("t").ShouldBe(1);
    }

    // 5.2.2-4 (A29)
    [Fact]
    public void Spec_5_2_2_TypeIsCaseSensitive()
    {
        var set = Set("""{"t": {"$type": "Number", "$value": 1}}""");

        set.Errors.Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.UnknownType, TokenErrorSeverity.Warning)]);
        Should.Throw<InvalidOperationException>(() => set.GetDouble("t"));
        set.GetRaw("t").GetRawText().ShouldBe("1");
    }

    [Fact]
    public void Spec_5_2_2_UnknownTypeKeptRawAndRejectedUnderStrict()
    {
        const string Json = """{"t": {"$type": "vendor.thing", "$value": {"a": 1}}}""";
        var set = Set(TokenDocument.Load(Json, new TokenLoadOptions { Strict = true }));

        set.Errors.Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.UnknownType, TokenErrorSeverity.Error)]);
        set.GetRaw("t").GetRawText().ShouldBe("{\"a\": 1}");
        set.Layers[0].ToString().ShouldBe(Json);
    }

    // 5.2.3-1
    [Fact]
    public void Spec_5_2_3_ExtensionsExposedRaw()
    {
        Set("""{"t": {"$type": "number", "$value": 1, "$extensions": {"org.tool": {"x": 1}}}}""").TryGetInfo("t", out var info).ShouldBeTrue();
        info!.Extensions!.Value.GetRawText().ShouldBe("{\"org.tool\": {\"x\": 1}}");
    }

    // 5.2.3-3
    [Fact]
    public void Spec_5_2_3_AnyJsonExtensionValueRoundTrips()
    {
        const string Json = """{"t": {"$type": "number", "$value": 1, "$extensions": {"a": "s", "b": 1.50, "c": true, "d": null, "e": [1, {}], "f": {"g": []}}}}""";
        var document = TokenDocument.Load(Json);

        document.Errors.ShouldBeEmpty();
        document.ToString().ShouldBe(Json);
    }

    // 5.2.3-7: Terrazzo's $extensions.mode is metadata here, never a value.
    [Fact]
    public void Spec_5_2_3_ExtensionsNeverChangeResolvedValue() =>
        Set("""{"t": {"$type": "number", "$value": 1, "$extensions": {"mode": {"dark": 2}}}}""").GetDouble("t").ShouldBe(1);

    // 5.2.4-1 (A21)
    [Fact]
    public void Spec_5_2_4_DeprecatedBooleanAndStringExposed()
    {
        var set = Set("""{"$type": "number", "a": {"$value": 1, "$deprecated": true}, "b": {"$value": 2, "$deprecated": "use a"}, "c": {"$value": 3, "$deprecated": false}}""");

        set.GetTokens().Select(t => (t.Path, t.IsDeprecated, t.DeprecationReason)).ShouldBe(
            [("a", true, (string?)null), ("b", true, "use a"), ("c", false, null)]);
    }

    [Fact]
    public void Spec_5_2_4_DeprecatedNumberIsReported() =>
        Set("""{"t": {"$type": "number", "$value": 1, "$deprecated": 5}}""").Errors.Select(e => (e.Kind, e.Path))
            .ShouldBe([(TokenErrorKind.InvalidPropertyValue, (string?)"t")]);

    // 5.2.4-2, the reading side: alias text in a reason is kept verbatim and is no reference (F03.7's rename test proves a
    // rename leaves it alone).
    [Fact]
    public void Spec_5_2_4_DeprecatedStringIsNotAReference()
    {
        var set = Set("""{"$type": "number", "t": {"$value": 1, "$deprecated": "use {nope} instead"}}""");

        set.Errors.ShouldBeEmpty();
        set.GetTokens().Single().DeprecationReason.ShouldBe("use {nope} instead");
    }

    // 6-1: a group named like a type types nothing.
    [Fact]
    public void Spec_6_GroupNameDoesNotInferType() =>
        Set("""{"color": {"accent": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}}""").Errors
            .Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingType, (string?)"color.accent")]);

    // 6.1-1 (A20)
    [Fact]
    public void Spec_6_1_ObjectWithoutValueIsGroup()
    {
        var set = Set("""{"g": {"$type": "number", "t": {"$value": 1}}}""");

        set.TryGetInfo("g", out var info).ShouldBeTrue();
        info!.IsGroup.ShouldBeTrue();
        Should.Throw<System.Collections.Generic.KeyNotFoundException>(() => set.GetDouble("g"));
    }

    // 6.1-3, the edit side (the error is TreeErrorKindTests' ValueAndChildren).
    [Fact]
    public void Spec_6_1_AddChildToTokenIsRefused()
    {
        const string Json = """{"t": {"$type": "number", "$value": 1}}""";
        var document = TokenDocument.Load(Json);

        var result = document.AddToken("t.c", "number", "2", null);

        result.Applied.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(TokenErrorKind.ValueAndChildren);
        document.ToString().ShouldBe(Json);
    }

    // 6.2-1
    [Fact]
    public void Spec_6_2_RootTokenResolves()
    {
        var set = Set("""{"accent": {"$type": "number", "$root": {"$value": 1}, "light": {"$value": 2}}}""");

        set.GetDouble("accent.$root").ShouldBe(1);
        set.GetTokens("number").Select(t => t.Path).ShouldBe(["accent.$root", "accent.light"]);
    }

    // 6.3-1
    [Fact]
    public void Spec_6_3_GroupPropertiesAreExposed()
    {
        Set("""{"g": {"$type": "number", "$description": "G", "$deprecated": "old", "$extensions": {"x": 1}, "t": {"$value": 1}}}""")
            .TryGetInfo("g", out var info).ShouldBeTrue();

        (info!.Type, info.Description, info.IsDeprecated, info.DeprecationReason, info.Extensions!.Value.GetRawText())
            .ShouldBe(((string?)"number", (string?)"G", true, (string?)"old", "{\"x\": 1}"));
    }

    [Fact]
    public void Spec_6_3_GroupTypeAppliesToNestedGroups() =>
        Set("""{"g": {"$type": "number", "h": {"i": {"t": {"$value": 1}}}}}""").GetDouble("g.h.i.t").ShouldBe(1);

    // 6.3.2-1
    [Fact]
    public void Spec_6_3_2_GroupExtensionsRoundTrip()
    {
        const string Json = """{"g": {"$extensions": {"org.tool": {"order": [2, 1]}}, "t": {"$type": "number", "$value": 1}}}""";
        var document = TokenDocument.Load(Json);

        document.Errors.ShouldBeEmpty();
        document.ToString().ShouldBe(Json);
    }

    // 6.4-1
    [Fact]
    public void Spec_6_4_ExtendsInheritsTokensAndProperties()
    {
        var set = Set("""{"base": {"$type": "number", "$description": "B", "a": {"$value": 1}}, "ext": {"$extends": "{base}"}}""");

        set.GetDouble("ext.a").ShouldBe(1);
        set.TryGetInfo("ext", out var info).ShouldBeTrue();
        (info!.Type, info.Description).ShouldBe(((string?)"number", (string?)"B"));
    }

    // 6.4.2-1 (A10 to A13)
    [Fact]
    public void Spec_6_4_3_LocalTokenReplacesInheritedTokenWhole()
    {
        var set = Set("""{"base": {"$type": "number", "a": {"$value": 1, "$description": "kept?"}}, "ext": {"$extends": "{base}", "a": {"$value": 2}}}""");

        set.GetDouble("ext.a").ShouldBe(2);
        set.TryGetInfo("ext.a", out var info).ShouldBeTrue();
        info!.Description.ShouldBeNull();
    }

    [Fact]
    public void Spec_6_4_2_ExtendingGroupInheritsTargetType() =>
        Set("""{"base": {"$type": "number", "a": {"$value": 1}}, "ext": {"$extends": "{base}", "b": {"$value": 2}}}""").GetDouble("ext.b").ShouldBe(2);

    // 6.4.4-1 (A14)
    [Fact]
    public void Spec_6_4_4_CircularExtendsIsReported() =>
        Set("""{"a": {"$extends": "{b}"}, "b": {"$extends": "{a}"}}""").Errors.Select(e => (e.Kind, e.Path))
            .ShouldBe([(TokenErrorKind.CircularExtends, (string?)"a"), (TokenErrorKind.CircularExtends, "b")]);

    [Fact]
    public void Spec_6_4_4_SiblingsMayExtendSameGroup()
    {
        var set = Set("""{"base": {"$type": "number", "a": {"$value": 1}}, "x": {"$extends": "{base}"}, "y": {"$extends": "{base}"}}""");

        set.Errors.ShouldBeEmpty();
        (set.GetDouble("x.a"), set.GetDouble("y.a")).ShouldBe((1d, 1d));
    }

    // 6.4.8-2 (A11): spec Examples 14 and 15 (a nested override that keeps its siblings; a multi-level override that keeps,
    // replaces and adds), as strings standing for the examples' legacy-looking values.
    [Fact]
    public void Spec_6_4_8_MergeMatchesSpecExamples14And15()
    {
        var example14 = Set("""
            {"$type": "vendor.text",
             "input": {"field": {"width": {"$value": "200px"}, "background": {"$value": "#fff"}}},
             "input-amount": {"$extends": "{input}", "field": {"width": {"$value": "100px"}}}}
            """);
        example14.GetRaw("input-amount.field.width").GetRawText().ShouldBe("\"100px\"");
        example14.GetRaw("input-amount.field.background").GetRawText().ShouldBe("\"#fff\"");

        var example15 = Set("""
            {"$type": "vendor.text",
             "base": {"color": {"$value": "#blue"}, "spacing": {"$value": "16px"}},
             "extended": {"$extends": "{base}", "color": {"$value": "#red"}, "border": {"$value": "1px solid"}}}
            """);
        example15.GetTokens().Where(t => t.Path.StartsWith("extended.", StringComparison.Ordinal))
            .Select(t => (t.Path, example15.GetRaw(t.Path).GetRawText()))
            .ShouldBe([("extended.color", "\"#red\""), ("extended.border", "\"1px solid\""), ("extended.spacing", "\"16px\"")]);
    }

    // 6.5-1
    [Fact]
    public void Spec_6_5_EmptyGroupIsValid()
    {
        const string Json = """{"g": {}}""";
        var set = Set(Json);

        set.Errors.ShouldBeEmpty();
        set.GetTokens().Single().Path.ShouldBe("g");
        set.Layers[0].ToString().ShouldBe(Json);
    }

    // 6.6.2-1 (A06, A07): Example 21.
    [Fact]
    public void Spec_6_6_2_RefToWholeTokenResolves() =>
        Set("""{"base": {"$type": "number", "$value": 4}, "alias": {"$ref": "#/base"}}""").GetDouble("alias").ShouldBe(4);

    // 6.7.1-1 (A24)
    private const string Precedence = """{"$type": "number", "base": {"a": {"$value": 1}, "b": {"$value": 2}}, "ext": {"$extends": "{base}", "c": {"$value": 3}, "a": {"$value": 9}}}""";

    [Fact]
    public void Spec_6_7_1_LocalTokenWinsOverInherited() => Set(Precedence).GetDouble("ext.a").ShouldBe(9);

    [Fact]
    public void Spec_6_7_1_InheritedTokensListedAfterLocalMembers() =>
        Set(Precedence).GetTokens().Where(t => t.Path.StartsWith("ext.", StringComparison.Ordinal)).Select(t => (t.Path, t.IsInherited))
            .ShouldBe([("ext.c", false), ("ext.a", false), ("ext.b", true)]);

    // 6.7.4-1 (A28): reported, never thrown.
    [Fact]
    public void Spec_6_7_4_CircularAliasIsReported() =>
        Set("""{"$type": "number", "a": {"$value": "{b}"}, "b": {"$ref": "#/a"}}""").Errors.Select(e => (e.Kind, e.Path))
            .ShouldBe([(TokenErrorKind.CircularAlias, (string?)"a"), (TokenErrorKind.CircularAlias, "b")]);

    // 6.7.4-3: Example 23.
    [Fact]
    public void Spec_6_7_4_ExtendsCycleReportsEveryGroup() =>
        Set("""{"a": {"$extends": "{b}"}, "b": {"$extends": "{c}"}, "c": {"$extends": "{a}"}}""").Errors.Select(e => (e.Kind, e.Path))
            .ShouldBe([(TokenErrorKind.CircularExtends, (string?)"a"), (TokenErrorKind.CircularExtends, "b"), (TokenErrorKind.CircularExtends, "c")]);

    // 6.8-1
    [Fact]
    public void Spec_6_8_PlainNestedGroupsLoad()
    {
        var set = Set("""{"brand": {"$type": "number", "spacing": {"small": {"$value": 4}, "large": {"$value": 16}}}}""");

        set.Errors.ShouldBeEmpty();
        set.GetDouble("brand.spacing.large").ShouldBe(16);
    }

    // 7.1.1-1 (A15 to A17): curly braces name only whole tokens.
    [Fact]
    public void Spec_7_1_1_AliasIntoValuePropertyIsReported()
    {
        var set = Set("""{"d": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}}, "a": {"$type": "number", "$value": "{d.value}"}, "b": {"$type": "number", "$value": "{d.$value}"}}""");

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe(
            [(TokenErrorKind.MissingAliasTarget, (string?)"a"), (TokenErrorKind.InvalidAliasSyntax, "b")]);
    }

    // 7.1.2-1 (A07): Example 32.
    [Fact]
    public void Spec_7_1_2_RefInPlaceOfValueResolves()
    {
        var set = Set("""{"colors": {"blue": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 1]}}}, "link": {"$type": "color", "$ref": "#/colors/blue/$value"}}""");

        set.Errors.ShouldBeEmpty();
        set.GetRaw("link").ShouldBe(set.GetRaw("colors.blue"));
    }

    // 7.2-1
    [Fact]
    public void Spec_7_2_AccessorReturnsResolvedValue() =>
        Set("""{"$type": "number", "a": {"$value": 5}, "b": {"$value": "{a}"}}""").GetDouble("b").ShouldBe(5);

    // 7.2-2: references stay in the document; the set holds the resolved values apart.
    [Fact]
    public void Spec_7_2_AliasTextPreservedOnSave()
    {
        const string Json = """{"$type": "number", "a": {"$value": 5}, "b": {"$value": "{a}"}}""";
        var document = TokenDocument.Load(Json);
        Set(document).GetDouble("b").ShouldBe(5);

        document.SetValue("a", 6).Applied.ShouldBeTrue();

        document.ToString().ShouldBe(Json.Replace("5", "6"));
    }

    // 7.2.2-1
    [Fact]
    public void Spec_7_2_2_AliasToAliasResolves() =>
        Set("""{"$type": "number", "a": {"$value": 5}, "b": {"$value": "{a}"}, "c": {"$value": "{b}"}}""").GetDouble("c").ShouldBe(5);

    // 7.2.3-2
    [Fact]
    public void Spec_7_2_3_CycleTokensHaveNoValue()
    {
        var set = Set("""{"$type": "number", "a": {"$value": "{b}"}, "b": {"$value": "{a}"}}""");

        set.TryGetDouble("a", out _).ShouldBeFalse();
        set.TryGetDouble("b", out _).ShouldBeFalse();
        set.TryGetRaw("a", out _).ShouldBeFalse();
    }

    // 7.4.1-1 (A06)
    [Fact]
    public void Spec_7_4_1_PointerEscapesResolve()
    {
        var set = Set("""{"$type": "number", "a/b": {"$value": 1}, "c~d": {"$value": 2}, "x": {"$ref": "#/a~1b"}, "y": {"$ref": "#/c~0d"}}""");

        (set.GetDouble("x"), set.GetDouble("y")).ShouldBe((1d, 2d));
    }

    [Fact]
    public void Spec_7_4_1_InvalidTildeEscapeIsReported() =>
        Set("""{"$type": "number", "a": {"$value": 1}, "x": {"$ref": "#/a~2"}}""").Errors.Select(e => (e.Kind, e.Path))
            .ShouldBe([(TokenErrorKind.InvalidPointer, (string?)"x")]);

    // 7.4.5-3
    [Fact]
    public void Spec_7_4_5_AliasToGroupIsReported() =>
        Set("""{"g": {"t": {"$type": "number", "$value": 1}}, "a": {"$value": "{g}"}}""").Errors.Select(e => (e.Kind, e.Path))
            .ShouldBe([(TokenErrorKind.AliasToGroup, (string?)"a")]);

    // 7.5.1-5: the cycle is found on the reference graph, so no value of the cycle is read or checked.
    [Fact]
    public void Spec_7_5_1_CycleDetectedBeforeResolution() =>
        Set("""{"$type": "number", "a": {"$value": "{b}"}, "b": {"$value": "{c}"}, "c": {"$value": "{a}"}}""").Errors
            .ShouldAllBe(e => e.Kind == TokenErrorKind.CircularAlias);

    // 7.5.1-6
    [Fact]
    public void Spec_7_5_1_RefTextPreservedOnSave()
    {
        const string Json = """{"$type": "number", "a": {"$value": 5}, "b": {"$ref": "#/a"}, "c": {"$value": {"$ref": "#/a/$value"}}}""";
        var document = TokenDocument.Load(Json);
        Set(document).GetDouble("b").ShouldBe(5);

        using var saved = new MemoryStream();
        document.Save(saved);

        Encoding.UTF8.GetString(saved.ToArray()).ShouldBe(Json);
    }

    // 7.5.2-1
    [Fact]
    public void Spec_7_5_2_AliasCannotIndexArray() =>
        Set("""{"ambiguous": {"data": {"$type": "cubicBezier", "$value": [0, 0, 1, 1]}}, "t": {"$type": "number", "$value": "{ambiguous.data.0}"}}""")
            .Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingAliasTarget, (string?)"t")]);

    // 7.5.3-5
    [Fact]
    public void Spec_7_5_3_PointerToMissingPropertyIsReported() =>
        Set("""{"d": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}}, "t": {"$type": "number", "$ref": "#/d/$value/nope"}}""")
            .Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingPointerTarget, (string?)"t")]);

    // 8-4 (A29)
    private const string Boolean = """{"flag": {"$type": "boolean", "$value": true}}""";

    [Fact]
    public void Spec_8_NonStandardTypeKeptRawWithWarning()
    {
        var set = Set(Boolean);

        set.Errors.Select(e => (e.Kind, e.Severity)).ShouldBe([(TokenErrorKind.UnknownType, TokenErrorSeverity.Warning)]);
        set.GetRaw("flag").Kind.ShouldBe(RawValueKind.True);
    }

    [Fact]
    public void Spec_8_NonStandardTypeRejectedUnderStrict() =>
        Set(TokenDocument.Load(Boolean, new TokenLoadOptions { Strict = true })).Errors.Select(e => (e.Kind, e.Severity))
            .ShouldBe([(TokenErrorKind.UnknownType, TokenErrorSeverity.Error)]);

    [Fact]
    public void Spec_8_TerrazzoBooleanTokenRoundTrips() => TokenDocument.Load(Boolean).ToString().ShouldBe(Boolean);

    // 8-5, 8-7, 8.7-2
    [Fact]
    public void Spec_8_NumberTokenWithStringValueIsReported() =>
        Set("""{"n": {"$type": "number", "$value": "1"}}""").Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"n")]);

    [Fact]
    public void Spec_8_NumberTokenWithObjectValueIsReported() =>
        Set("""{"n": {"$type": "number", "$value": {"value": 1}}}""").Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.TypeMismatch, (string?)"n")]);

    [Fact]
    public void Spec_8_7_NumberWithStringValueIsReported()
    {
        var set = Set("""{"n": {"$type": "number", "$value": "12"}}""");

        set.Errors.Single().Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        set.TryGetDouble("n", out _).ShouldBeFalse();
    }

    [Fact]
    public void Spec_8_7_NumberFormattingRoundTrips()
    {
        const string Json = """{"$type": "number", "a": {"$value": 1.50}, "b": {"$value": 1e3}, "c": {"$value": -0}, "d": {"$value": 1E-7}}""";
        var set = Set(Json);

        set.Layers[0].ToString().ShouldBe(Json);
        (set.GetDouble("a"), set.GetDouble("b"), set.GetDouble("d")).ShouldBe((1.5, 1000d, 1e-7));
        BitConverter.DoubleToInt64Bits(set.GetDouble("c")).ShouldBe(BitConverter.DoubleToInt64Bits(-0d));
        set.GetRaw("a").GetRawText().ShouldBe("1.50");
    }

    // 9-1 (A18), the reading side: sub-value references are recorded with their spans for F03.7's rename
    // (Spec_9_CompositeSubValueAliasRewrittenOnRename).
    [Fact]
    public void Spec_9_CompositeSubValueAliasesAreRecorded()
    {
        const string Json = """
            {"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}},
             "w": {"$type": "dimension", "$value": {"value": 1, "unit": "px"}},
             "b": {"$type": "border", "$value": {"color": "{c}", "width": "{w}", "style": "solid"}}}
            """;
        var document = TokenDocument.Load(Json);

        TokenResolver.Resolve(document).TryGet("b", out var border).ShouldBeTrue();

        border.References.Select(r => (r.Target.Text, r.Pointer, Json.Substring(r.Span.Start, r.Span.Length)))
            .ShouldBe([("c", "/color", "\"{c}\""), ("w", "/width", "\"{w}\"")]);
    }

    // 9.2-1: a group whose members are named like a shadow's is a group, never a shadow.
    [Fact]
    public void Spec_9_2_GroupShapedLikeShadowIsNotAShadow()
    {
        var set = Set("""
            {"shadow": {"color": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}},
                        "offsetX": {"$type": "dimension", "$value": {"value": 1, "unit": "px"}}}}
            """);

        set.Errors.ShouldBeEmpty();
        set.TryGetInfo("shadow", out var info).ShouldBeTrue();
        (info!.IsGroup, info.Type).ShouldBe((true, (string?)null));
        set.GetTokens("shadow").ShouldBeEmpty();
    }

    private static TokenSet Set(string json) => Set(TokenDocument.Load(json));

    private static TokenSet Set(TokenDocument document)
    {
        var set = new TokenSet();
        set.AddLayer(document);
        return set;
    }
}

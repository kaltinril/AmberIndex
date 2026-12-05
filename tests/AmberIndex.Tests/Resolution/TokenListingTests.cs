using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The listing (T02.8.4): every token and group of the merged view, for a picker or an editor's tree, in document order
/// (an extending group's own members first, matrix A24), with type, description, deprecation, extensions, defining layer
/// and error state; filterable by type. Groups are listed too, decided for the editor's browsing (phase-04 Open questions).
/// </summary>
public sealed class TokenListingTests
{
    [Fact]
    public void Tokens_and_groups_are_listed_in_document_order_with_their_details()
    {
        var set = Set("""
            {"$description": "root",
             "Enemy": {"$type": "number", "$description": "Enemies", "$extensions": {"org.tool": 1},
               "Speed": {"$value": 120, "$description": "px per second", "$deprecated": true},
               "Boss": {"Eye": {"$value": "{Enemy.Speed}"}},
               "Bad": {"$value": "x"}},
             "flag": {"$type": "boolean", "$value": true, "$deprecated": "use switch"}}
            """);

        set.GetTokens().Select(t => (t.Path, t.IsGroup, t.Type, t.Kind, t.IsInError)).ShouldBe(
        [
            ("Enemy", true, (string?)"number", TokenValueKind.Raw, false),
            ("Enemy.Speed", false, "number", TokenValueKind.Number, false),
            ("Enemy.Boss", true, null, TokenValueKind.Raw, false),
            ("Enemy.Boss.Eye", false, "number", TokenValueKind.Number, false),
            ("Enemy.Bad", false, "number", TokenValueKind.Raw, true),
            ("flag", false, "boolean", TokenValueKind.Raw, false),
        ]);
        var enemy = Info(set, "Enemy");
        enemy.Description.ShouldBe("Enemies");
        enemy.Extensions!.Value.GetRawText().ShouldBe("{\"org.tool\": 1}");
        var speed = Info(set, "Enemy.Speed");
        speed.Description.ShouldBe("px per second");
        speed.IsDeprecated.ShouldBeTrue();
        speed.DeprecationReason.ShouldBeNull();
        Info(set, "flag").DeprecationReason.ShouldBe("use switch");
        Info(set, "Enemy.Boss.Eye").IsDeprecated.ShouldBeFalse();
    }

    [Fact]
    public void Spec_6_3_1_GroupDeprecationCascadesUnlessOverridden()
    {
        var set = Set("""
            {"old": {"$deprecated": "Use new", "$type": "number", "a": {"$value": 1}, "b": {"$value": 2, "$deprecated": false},
                     "inner": {"c": {"$value": 3}}},
             "new": {"$type": "number", "d": {"$value": 4}}}
            """);

        set.Errors.ShouldBeEmpty();
        set.GetTokens().Select(t => (t.Path, t.IsDeprecated, t.DeprecationReason)).ShouldBe(
        [
            ("old", true, (string?)"Use new"),
            ("old.a", true, "Use new"),
            ("old.b", false, null),
            ("old.inner", true, "Use new"),
            ("old.inner.c", true, "Use new"),
            ("new", false, null),
            ("new.d", false, null),
        ]);
    }

    [Fact]
    public void The_listing_filters_tokens_by_type()
    {
        var set = Set("""{"a": {"$type": "number", "$value": 1}, "g": {"$type": "color", "c": {"$value": {}}}, "b": {"$value": "{a}"}}""");

        set.GetTokens("number").Select(t => t.Path).ShouldBe(["a", "b"]);
        set.GetTokens("color").Select(t => t.Path).ShouldBe(["g.c"]);
        set.GetTokens("Number").ShouldBeEmpty();
    }

    // Matrix A24 and spec 6.4.2: inherited tokens and groups are listed after the extending group's own members, marked
    // inherited, with the inherited group properties.
    [Fact]
    public void Inherited_tokens_and_groups_are_listed()
    {
        var set = Set("""
            {"$type": "number",
             "base": {"$description": "Base", "a": {"$value": 1}, "n": {"$description": "Nested", "m": {"$value": 2}}},
             "ext": {"$extends": "{base}", "z": {"$value": 3}}}
            """);

        set.GetTokens().Where(t => t.Path.StartsWith("ext", System.StringComparison.Ordinal))
            .Select(t => (t.Path, t.IsGroup, t.IsInherited)).ShouldBe(
            [("ext", true, false), ("ext.z", false, false), ("ext.a", false, true), ("ext.n", true, true), ("ext.n.m", false, true)]);
        Info(set, "ext").Description.ShouldBe("Base");
        Info(set, "ext.n").Description.ShouldBe("Nested");
    }

    [Fact]
    public void Each_entry_names_the_layer_that_defines_it()
    {
        var set = Set("""{"$type": "number", "g": {"a": {"$value": 1}, "b": {"$value": 2}}}""", """{"g": {"b": {"$value": 3}, "c": {"$value": 4}}}""");

        set.GetTokens().Select(t => (t.Path, t.LayerIndex)).ShouldBe([("g", 1), ("g.a", 0), ("g.b", 1), ("g.c", 1)]);
    }

    // Phase 04 Open questions (accepted by default, 2026-11-30): the listing gives each token's $value as written, so an
    // editor can show and edit an alias's text, not only the value it resolves to; the written layer's text for an
    // override, the defining token's for an inherited copy, and nothing for a group or a $ref token.
    [Fact]
    public void Each_token_gives_its_value_as_written()
    {
        var set = Set(
            """{"$type": "number", "Enemy": {"Speed": {"$value": 1.50}, "Eye": {"$value": "{Enemy.Speed}"}, "Ref": {"$ref": "#/Enemy/Speed"}}, "base": {"t": {"$value": 2}}, "ext": {"$extends": "{base}"}}""",
            """{"Enemy": {"Speed": {"$value": 3e0}}}""");

        Info(set, "Enemy.Eye").WrittenValue!.Value.GetRawText().ShouldBe("\"{Enemy.Speed}\"");
        Info(set, "Enemy.Speed").WrittenValue!.Value.GetRawText().ShouldBe("3e0");
        Info(set, "ext.t").WrittenValue!.Value.GetRawText().ShouldBe("2");
        Info(set, "Enemy.Ref").WrittenValue.ShouldBeNull();
        Info(set, "Enemy").WrittenValue.ShouldBeNull();
        set.GetDouble("Enemy.Eye").ShouldBe(3);
    }

    // A whole-value reference's target path, read from the alias or pointer as written (matrix A07): the token a pointer
    // names, or holds the place it points into; null for a literal and a group.
    [Fact]
    public void ReferencedPath_is_the_path_a_whole_value_alias_or_ref_names()
    {
        var set = Set("""
            {"$type": "number",
             "base": {"$value": 1},
             "alias": {"$value": "{base}"},
             "ref": {"$ref": "#/base"},
             "refValue": {"$ref": "#/base/$value"},
             "valueRef": {"$value": {"$ref": "#/base"}},
             "a/b": {"$value": 5},
             "escaped": {"$ref": "#/a~1b"},
             "dims": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}},
             "inside": {"$ref": "#/dims/$value/value"},
             "missing": {"$value": "{nowhere}"},
             "g": {"x": {"$value": 3}},
             "derived": {"$extends": "{g}"}}
            """);

        Info(set, "alias").ReferencedPath.ShouldBe("base");
        Info(set, "ref").ReferencedPath.ShouldBe("base");
        Info(set, "refValue").ReferencedPath.ShouldBe("base");
        Info(set, "valueRef").ReferencedPath.ShouldBe("base");
        Info(set, "escaped").ReferencedPath.ShouldBe("a/b");
        Info(set, "inside").ReferencedPath.ShouldBe("dims");
        Info(set, "missing").ReferencedPath.ShouldBe("nowhere");
        Info(set, "base").ReferencedPath.ShouldBeNull();
        Info(set, "dims").ReferencedPath.ShouldBeNull();
        Info(set, "g").ReferencedPath.ShouldBeNull();
        Info(set, "g.x").ReferencedPath.ShouldBeNull();
        set.GetDouble("escaped").ShouldBe(5);
        set.GetDouble("inside").ShouldBe(4);
    }

    // Every token a value names, for "used by": the whole-value reference, aliases where the token's type reads them
    // (matrix A18) and {"$ref"} objects anywhere in the value (A07), each once, in source order.
    [Fact]
    public void GetReferencedPaths_lists_every_token_the_value_names_inside_composites_too()
    {
        var set = Set("""
            {"tint": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}},
             "gap": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}},
             "frame": {"$type": "border", "$value": {"color": "{tint}", "width": {"$ref": "#/gap"}, "style": "solid"}},
             "custom": {"$type": "custom", "$value": {"a": ["{gap}", {"$ref": "#/tint/$value"}], "b": "{gap}"}},
             "plain": {"$type": "number", "$value": 1},
             "alias": {"$value": "{plain}"},
             "ref": {"$ref": "#/plain"},
             "g": {"x": {"$type": "number", "$value": 2}}}
            """);

        Info(set, "frame").GetReferencedPaths().ShouldBe(["tint", "gap"]);
        Info(set, "custom").GetReferencedPaths().ShouldBe(["gap", "tint"]);
        Info(set, "alias").GetReferencedPaths().ShouldBe(["plain"]);
        Info(set, "ref").GetReferencedPaths().ShouldBe(["plain"]);
        Info(set, "plain").GetReferencedPaths().ShouldBeEmpty();
        Info(set, "g").GetReferencedPaths().ShouldBeEmpty();
        set.GetBorder("frame").Width.ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
    }

    // T02.8.2 (QA on PR #37): an error with no path, such as ExtendsTooLarge, blocks no token and not the whole set.
    [Fact]
    public void An_error_with_no_path_blocks_nothing()
    {
        var json = new System.Text.StringBuilder("{\"$type\": \"number\", \"ok\": {\"$value\": 7}, \"l0\": {\"t\": {\"$value\": 1}}");
        for (var level = 1; level <= 40; level++)
        {
            json.Append(", \"l").Append(level).Append("\": {\"a\": {\"$extends\": \"{l").Append(level - 1)
                .Append("}\"}, \"b\": {\"$extends\": \"{l").Append(level - 1).Append("}\"}}");
        }

        var set = Set(json.Append('}').ToString());

        set.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.ExtendsTooLarge, (string?)null)]);
        set.GetDouble("ok").ShouldBe(7);
        set.GetTokens().ShouldAllBe(t => !t.IsInError);
    }
}

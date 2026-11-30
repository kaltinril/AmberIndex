using System;
using System.Linq;
using System.Text;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// <c>$extends</c> and <c>$root</c> (T02.6.1 to T02.6.3): a group inherits the tokens and properties of the group it
/// extends, a local token replaces an inherited one whole, nested groups merge by path (spec 6.4.2, 6.4.3; conformance
/// matrix A10, A11), inherited tokens are typed where they land (A12), inherited paths are real paths for aliases while
/// aliases inside inherited tokens keep their targets (A13), and an extending group lists its own members first (A24).
/// Each inherited token keeps the defining token's text (T02.6.2).
/// </summary>
public sealed class ExtendsResolutionTests
{
    [Theory]
    [InlineData("{base}")]
    [InlineData("#/base")]
    public void Spec_6_4_ExtendsInheritsTokensAndProperties_and_6_4_5_ExtendsWithPointerStringResolves(string reference)
    {
        var resolved = Resolve("""{"base": {"$type": "number", "a": {"$value": 1}, "b": {"$value": 2}}, "ext": {"$extends": "REF"}}""".Replace("REF", reference));

        resolved.Errors.ShouldBeEmpty();
        var a = Get(resolved, "ext.a");
        a.Node.ShouldBeSameAs(Get(resolved, "base.a").Node);
        a.Path.ShouldBe("ext.a");
        a.Type.ShouldBe("number");
        a.TypeSource.ShouldBe(TypeSource.Group);
        a.ValueToken.ShouldBeSameAs(a);
        a.Value!.Value.GetRawText().ShouldBe("1");
        Get(resolved, "ext.b").Value!.Value.GetRawText().ShouldBe("2");
    }

    // Spec 6.4.3, matrix A11: none of the inherited token's members survive, its $type and $description included.
    [Fact]
    public void Spec_6_4_3_LocalTokenReplacesInheritedTokenWhole_and_new_local_paths_are_added()
    {
        var resolved = Resolve("""
            {"$type": "dimension",
             "base": {"a": {"$type": "number", "$description": "base", "$value": 1}, "b": {"$type": "number", "$value": 2}},
             "ext": {"$extends": "{base}", "a": {"$value": {"value": 3, "unit": "px"}}, "c": {"$type": "number", "$value": 4}}}
            """);

        resolved.Errors.ShouldBeEmpty();
        var a = Get(resolved, "ext.a");
        a.Node.Path.ShouldBe("ext.a");
        a.Type.ShouldBe("dimension");
        a.Node.Description.ShouldBeNull();
        Get(resolved, "ext.b").Node.Path.ShouldBe("base.b");
        Get(resolved, "ext.c").Node.Path.ShouldBe("ext.c");
    }

    [Fact]
    public void Spec_6_4_3_NestedGroupsDeepMerge()
    {
        var resolved = Resolve("""
            {"$type": "number",
             "base": {"g": {"x": {"$value": 1}, "y": {"$value": 2}, "deep": {"d": {"$value": 5}}}},
             "ext": {"$extends": "{base}", "g": {"y": {"$value": 3}, "z": {"$value": 4}, "deep": {"e": {"$value": 6}}}}}
            """);

        resolved.Errors.ShouldBeEmpty();
        Origins(resolved, "ext.").ShouldBe(
        [
            ("ext.g.y", "ext.g.y"), ("ext.g.z", "ext.g.z"), ("ext.g.deep.e", "ext.g.deep.e"), ("ext.g.deep.d", "base.g.deep.d"), ("ext.g.x", "base.g.x"),
        ]);
    }

    // Matrix A24: in an extending group, its own members (the $root token among them) in document order, then the inherited
    // ones not overridden, in their source order.
    [Fact]
    public void Spec_6_7_1_LocalTokenWinsOverInherited_and_InheritedTokensListedAfterLocalMembers()
    {
        var resolved = Resolve("""
            {"$type": "number",
             "base": {"$root": {"$value": 1}, "p": {"$value": 2}, "q": {"$value": 3}, "n": {"m": {"$value": 4}}},
             "ext": {"$extends": "{base}", "z": {"$value": 5}, "q": {"$value": 6}}}
            """);

        resolved.Errors.ShouldBeEmpty();
        Origins(resolved, "ext.").ShouldBe(
            [("ext.z", "ext.z"), ("ext.q", "ext.q"), ("ext.$root", "base.$root"), ("ext.p", "base.p"), ("ext.n.m", "base.n.m")]);
    }

    [Fact]
    public void Spec_6_2_RootTokenResolves_through_extends()
    {
        var resolved = Resolve("""{"base": {"$type": "number", "$root": {"$value": 7}}, "ext": {"$extends": "{base}"}, "x": {"$value": "{ext.$root}"}}""");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "x").Value!.Value.GetRawText().ShouldBe("7");
        Get(resolved, "ext.$root").Path.ShouldBe("ext.$root");
    }

    // Matrix A13: an inherited path is a real path; an alias inside an inherited token keeps its absolute target.
    [Fact]
    public void Spec_6_4_2_AliasToInheritedPathResolves_and_InheritedAliasKeepsAbsoluteTarget()
    {
        var resolved = Resolve("""
            {"$type": "number",
             "base": {"a": {"$value": "{base.b}"}, "b": {"$value": 1}},
             "ext": {"$extends": "{base}", "b": {"$value": 2}},
             "x": {"$value": "{ext.a}"}, "y": {"$ref": "#/ext/b"}}
            """);

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "ext.a").ValueToken!.Path.ShouldBe("base.b");
        Get(resolved, "x").Value!.Value.GetRawText().ShouldBe("1");
        Get(resolved, "y").Value!.Value.GetRawText().ShouldBe("2");
    }

    // Matrix A12: typed where it lands; the extending group's own $type wins over the inherited one.
    [Fact]
    public void Spec_6_7_3_InheritedTokenTakesExtendingGroupType()
    {
        var resolved = Resolve("""
            {"base": {"$type": "color", "p": {"$value": {"colorSpace": "srgb", "components": [0, 0, 0]}}},
             "ext": {"$extends": "{base}", "$type": "dimension"}, "plain": {"$extends": "{base}"}}
            """);

        Get(resolved, "ext.p").Type.ShouldBe("dimension");
        Get(resolved, "plain.p").Type.ShouldBe("color");
        Get(resolved, "plain.p").TypeMember!.ValueSpan.ShouldBe(Get(resolved, "base.p").TypeMember!.ValueSpan);
    }

    // Spec 6.7.3, matrix A12: a local token in an extending group takes the $type its group inherits.
    [Fact]
    public void Spec_6_7_3_ExtendedGroupTypeApplies()
    {
        var resolved = Resolve("""{"$type": "color", "base": {"$type": "number"}, "ext": {"$extends": "{base}", "q": {"$value": 1}}}""");

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "ext.q").Type.ShouldBe("number");
    }

    // Matrix A12: a type found only on an ancestor of the target group is not carried.
    [Fact]
    public void A_type_only_on_an_ancestor_of_the_target_is_not_inherited()
    {
        var resolved = Resolve("""{"lib": {"$type": "number", "base": {"p": {"$value": 1}}}, "ext": {"$extends": "{lib.base}"}}""");

        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.MissingType, (string?)"ext.p")]);
        Get(resolved, "lib.base.p").Type.ShouldBe("number");
    }

    [Fact]
    public void Spec_6_4_4_MultiLevelExtendsResolves_and_SiblingsMayExtendSameGroup()
    {
        var resolved = Resolve("""
            {"$type": "number", "a": {"x": {"$value": 1}}, "b": {"$extends": "{a}", "y": {"$value": 2}}, "c": {"$extends": "{b}", "z": {"$value": 3}},
             "s1": {"$extends": "{a}"}, "s2": {"$extends": "{a}"}}
            """);

        resolved.Errors.ShouldBeEmpty();
        Origins(resolved, "c.").ShouldBe([("c.z", "c.z"), ("c.y", "b.y"), ("c.x", "a.x")]);
        Origins(resolved, "s").ShouldBe([("s1.x", "a.x"), ("s2.x", "a.x")]);
    }

    // Matrix A14: a group may extend its own descendant.
    [Fact]
    public void Spec_6_4_4_ExtendingDescendantIsAllowed()
    {
        var resolved = Resolve("""{"$type": "number", "g": {"$extends": "{g.inner}", "inner": {"x": {"$value": 1}}}}""");

        resolved.Errors.ShouldBeEmpty();
        Origins(resolved, "g.").ShouldBe([("g.inner.x", "g.inner.x"), ("g.x", "g.inner.x")]);
    }

    // T13.2.1: wide fan-out costs one entry per inherited token.
    [Fact]
    public void Wide_fan_out_resolves_every_inherited_token()
    {
        var json = new StringBuilder("{\"$type\": \"number\", \"base\": {");
        for (var i = 0; i < 100; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"t").Append(i).Append("\": {\"$value\": ").Append(i).Append('}');
        }

        json.Append('}');
        for (var i = 0; i < 1000; i++)
        {
            json.Append(", \"e").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var resolved = Resolve(json.Append('}').ToString());

        resolved.Errors.ShouldBeEmpty();
        resolved.Tokens.Count.ShouldBe(100 * 1001);
        Get(resolved, "e999.t99").Value!.Value.GetRawText().ShouldBe("99");
    }

    // "Seamless for the consumer": theme variants of one large base, written compactly or pretty-printed, are well within
    // the merge limits; inherited paths cost nothing until a finding or a listing needs one.
    [Theory]
    [InlineData(90, false)]
    [InlineData(100, true)]
    public void Many_variants_of_a_large_base_resolve_within_the_limits(int variants, bool indented)
    {
        var newline = indented ? "\n      " : string.Empty;
        var json = new StringBuilder("{\"brand\":{\"base\":{\"$type\":\"number\"");
        for (var i = 0; i < 2000; i++)
        {
            json.Append(',').Append(newline).Append("\"spacing-token-").Append(i.ToString("0000", System.Globalization.CultureInfo.InvariantCulture)).Append("\":{\"$value\":").Append(i).Append('}');
        }

        json.Append("},\"themes\":{");
        for (var i = 0; i < variants; i++)
        {
            json.Append(i == 0 ? string.Empty : ",").Append(newline).Append("\"variant-").Append(i.ToString("00", System.Globalization.CultureInfo.InvariantCulture))
                .Append("\":{\"$extends\":\"{brand.base}\"}");
        }

        var resolved = Resolve(json.Append("}}}").ToString());

        resolved.Errors.ShouldBeEmpty();
        resolved.Tokens.Count.ShouldBe(2000 * (variants + 1));
        Get(resolved, "brand.themes.variant-" + (variants - 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ".spacing-token-1999").Type.ShouldBe("number");
    }

    // Spec 6.7.4, Phase 13: a chain of targets is followed without recursion, in either written order.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_long_extends_chain_does_not_overflow_the_stack(bool forward)
    {
        const int Groups = 10_000;
        var json = new StringBuilder("{\"$type\": \"number\", \"g0\": {\"t\": {\"$value\": 1}}");
        for (var i = 1; i <= Groups; i++)
        {
            var index = forward ? i : Groups + 1 - i;
            json.Append(", \"g").Append(index).Append("\": {\"$extends\": \"{g").Append(index - 1).Append("}\"}");
        }

        var resolved = Resolve(json.Append('}').ToString());

        resolved.Errors.ShouldBeEmpty();
        Get(resolved, "g" + Groups + ".t").Node.Path.ShouldBe("g0.t");
        resolved.Tokens.Count.ShouldBe(Groups + 1);
    }

    private static (string Path, string Origin)[] Origins(ResolvedTokens resolved, string prefix) =>
        resolved.Tokens.Where(t => t.Path.StartsWith(prefix, StringComparison.Ordinal)).Select(t => (t.Path, t.Node.Path)).ToArray();

    private static ResolvedTokens Resolve(string json) => TypeDeterminationTests.Resolve(json);

    private static ResolvedToken Get(ResolvedTokens resolved, string path) => AliasResolutionTests.Get(resolved, path);
}

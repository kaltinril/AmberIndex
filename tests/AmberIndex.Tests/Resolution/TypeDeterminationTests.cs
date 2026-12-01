using System.Linq;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Type determination (T02.3.1, T02.3.2): a token's own <c>$type</c>, else the resolved type of the token its whole
/// value aliases, else the nearest group's <c>$type</c> (spec 5.2.2; conformance matrix A05, A20; spec 6.2, 6.3).
/// </summary>
public sealed class TypeDeterminationTests
{
    [Fact]
    public void Spec_5_2_2_ExplicitTypeIsUsed()
    {
        var token = Token("{\"g\": {\"$type\": \"dimension\", \"t\": {\"$value\": 1, \"$type\": \"number\"}}}", "g.t");

        token.Type.ShouldBe("number");
        token.TypeSource.ShouldBe(TypeSource.Explicit);
        token.TypeMember.ShouldBeSameAs(token.Node.TypeMember);
    }

    [Fact]
    public void Spec_5_2_2_TypeInheritedFromNearestGroup()
    {
        var resolved = Resolve(
            "{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 1}, \"h\": {\"u\": {\"$value\": 2}}}}");

        resolved.Errors.ShouldBeEmpty();
        foreach (var path in new[] { "g.t", "g.h.u" })
        {
            resolved.TryGet(path, out var token).ShouldBeTrue(path);
            token.Type.ShouldBe("number", path);
            token.TypeSource.ShouldBe(TypeSource.Group, path);
            token.TypeMember!.ValueSpan.Start.ShouldBe(Offset("{\"g\": {\"$type\": \"number\"", "\"number\""), path);
        }
    }

    [Fact]
    public void Spec_6_3_GroupTypeAppliesToNestedGroups_and_the_nearer_group_wins()
    {
        var resolved = Resolve(
            "{\"$type\": \"color\", \"g\": {\"$type\": \"number\", \"h\": {\"$type\": \"duration\", \"t\": {\"$value\": {\"value\": 1, \"unit\": \"ms\"}}}, \"u\": {\"$value\": 1}}, \"v\": {\"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}}");

        resolved.Tokens.Select(t => (t.Path, t.Type)).ShouldBe([("g.h.t", "duration"), ("g.u", "number"), ("v", "color")]);
        resolved.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Spec_6_1_RootTypeInheritsToAllTokens()
    {
        var token = Token("{\"$type\": \"number\", \"a\": {\"b\": {\"$value\": 1}}}", "a.b");

        token.Type.ShouldBe("number");
        token.TypeSource.ShouldBe(TypeSource.Group);
    }

    [Fact]
    public void Spec_6_2_RootTokenInheritsGroupType()
    {
        var token = Token("{\"accent\": {\"$type\": \"number\", \"$root\": {\"$value\": 1}}}", "accent.$root");

        token.Type.ShouldBe("number");
        token.TypeSource.ShouldBe(TypeSource.Group);
    }

    [Fact]
    public void Spec_5_2_2_AliasTakesTargetType()
    {
        var resolved = Resolve("{\"base\": {\"$value\": 1, \"$type\": \"number\"}, \"alias\": {\"$value\": \"{base}\"}}");

        resolved.Errors.ShouldBeEmpty();
        resolved.TryGet("alias", out var alias).ShouldBeTrue();
        alias.Type.ShouldBe("number");
        alias.TypeSource.ShouldBe(TypeSource.Reference);
    }

    // A05: the alias step comes before the group step, so an untyped alias in a group of another type is not an error.
    [Fact]
    public void Spec_5_2_2_AliasTypeWinsOverGroupType()
    {
        var resolved = Resolve(
            "{\"n\": {\"$value\": 1, \"$type\": \"number\"}, \"sizes\": {\"$type\": \"dimension\", \"a\": {\"$value\": \"{n}\"}}}");

        resolved.Errors.ShouldBeEmpty();
        resolved.TryGet("sizes.a", out var alias).ShouldBeTrue();
        alias.Type.ShouldBe("number");
        alias.TypeSource.ShouldBe(TypeSource.Reference);
    }

    // The target's resolved type is followed down an untyped chain to the token that has a type, own or inherited.
    [Fact]
    public void Alias_chain_takes_the_type_at_its_end()
    {
        var resolved = Resolve(
            "{\"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{g.c}\"}, \"g\": {\"$type\": \"duration\", \"c\": {\"$value\": {\"value\": 1, \"unit\": \"s\"}}}}");

        resolved.Errors.ShouldBeEmpty();
        resolved.Tokens.Select(t => (t.Path, t.Type, t.TypeSource)).ShouldBe(
            [("a", "duration", TypeSource.Reference), ("b", "duration", TypeSource.Reference), ("g.c", "duration", TypeSource.Group)]);
    }

    // A string with braces that is not wholly an alias is a value, so the token's type comes from its group.
    [Fact]
    public void Spec_7_1_1_PartialBraceStringIsNotAnAlias()
    {
        var token = Token("{\"$type\": \"fontFamily\", \"t\": {\"$value\": \"{a} b\"}, \"a\": {\"$value\": 1, \"$type\": \"number\"}}", "t");

        token.Type.ShouldBe("fontFamily");
        token.TypeSource.ShouldBe(TypeSource.Group);
    }

    // Phase 03's number edits replace the value, so after an edit a token without its own $type takes its nearest group's,
    // whatever its alias or its own $type say now.
    [Fact]
    public void Nearest_group_type_ignores_the_alias_and_the_own_type()
    {
        var document = TokenDocument.Load(
            "{\"$type\": \"color\", \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{n}\"}, \"u\": {\"$value\": 1, \"$type\": \"duration\"}}, \"n\": {\"$value\": 1, \"$type\": \"dimension\"}, \"v\": {\"$value\": 2}}");
        var resolved = TokenResolver.Resolve(document);

        Nearest(resolved, "g.t").ShouldBe(("number", document.FindNode("g")));
        Nearest(resolved, "g.u").ShouldBe(("number", document.FindNode("g")));
        Nearest(resolved, "v").ShouldBe(("color", document.Root));
        Nearest(Resolve("{\"t\": {\"$value\": 1}}"), "t").ShouldBe((null, null));
    }

    private static (string?, AmberIndex.Reading.ObjectNode?) Nearest(ResolvedTokens resolved, string path)
    {
        resolved.TryGet(path, out var token).ShouldBeTrue(path);
        var found = token.NearestGroupType();
        return (found?.Member.Text, found?.Node);
    }

    [Theory]
    [InlineData("color", true)]
    [InlineData("dimension", true)]
    [InlineData("fontFamily", true)]
    [InlineData("fontWeight", true)]
    [InlineData("duration", true)]
    [InlineData("cubicBezier", true)]
    [InlineData("number", true)]
    [InlineData("strokeStyle", true)]
    [InlineData("border", true)]
    [InlineData("transition", true)]
    [InlineData("shadow", true)]
    [InlineData("gradient", true)]
    [InlineData("typography", true)]
    [InlineData("Number", false)]
    [InlineData("boolean", false)]
    [InlineData("string", false)]
    [InlineData("vendor.thing", false)]
    [InlineData("", false)]
    public void Spec_8_TypeNamesMatchExactly(string type, bool defined) => TypeDetermination.IsDefined(type).ShouldBe(defined);

    internal static ResolvedTokens Resolve(string json, bool strict = false) =>
        TokenResolver.Resolve(TokenDocument.Load(json, new TokenLoadOptions { Strict = strict }));

    private static ResolvedToken Token(string json, string path)
    {
        var resolved = Resolve(json);
        resolved.Errors.ShouldBeEmpty();
        resolved.TryGet(path, out var token).ShouldBeTrue(path);
        return token;
    }

    private static int Offset(string json, string text) => json.IndexOf(text, System.StringComparison.Ordinal);
}

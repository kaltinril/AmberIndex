using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Reading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// The document tree (T02.2.1, T02.2.4, T02.2.5): groups and tokens with their dot paths (spec 5.1, 6.1, 6.7.2),
/// reference objects recorded but not resolved (conformance matrix A07), <c>$description</c>, <c>$deprecated</c>
/// and <c>$extensions</c> exposed without interpretation (spec 5.2), group deprecation cascading (spec 6.3.1), and
/// unknown <c>$</c> properties and note members kept raw and exposed through <see cref="TokenDocument.GetExtraMembers(string)"/>.
/// </summary>
public sealed class DocumentTreeTests
{
    [Fact]
    public void Spec_5_1_ObjectWithValueIsToken_and_6_1_ObjectWithoutValueIsGroup()
    {
        var document = TokenDocument.Load(
            "{\"Enemy\": {\"Boss\": {\"Speed\": {\"$value\": 120, \"$type\": \"number\"}}, \"Grunt\": {\"$value\": 1.50, \"$type\": \"number\"}}}");

        document.Errors.ShouldBeEmpty();
        var root = document.Root.ShouldNotBeNull();
        root.Kind.ShouldBe(NodeKind.Group);
        root.Path.ShouldBe(string.Empty);
        Node(document, "Enemy").Kind.ShouldBe(NodeKind.Group);
        Node(document, "Enemy.Boss").Kind.ShouldBe(NodeKind.Group);
        var speed = Node(document, "Enemy.Boss.Speed");
        speed.Kind.ShouldBe(NodeKind.Token);
        speed.Path.ShouldBe("Enemy.Boss.Speed");
        speed.Holder!.Role.ShouldBe(MemberRole.ChildToken);
        var raw = speed.RawValue.ShouldNotBeNull();
        raw.GetRawText().ShouldBe("120");
        raw.Kind.ShouldBe(RawValueKind.Number);
        raw.Type.ShouldBeNull();
        Node(document, "Enemy.Grunt").RawValue!.Value.GetRawText().ShouldBe("1.50");
        Node(document, "Enemy").Holder!.Role.ShouldBe(MemberRole.ChildGroup);
    }

    [Fact]
    public void Spec_6_1_GroupHoldsTokensGroupsAndProperties()
    {
        var document = TokenDocument.Load(
            "{\"g\": {\"$type\": \"number\", \"$description\": \"Sizes\", \"$extends\": \"{base}\", \"t\": {\"$value\": 1}, \"h\": {}}}");

        var group = Node(document, "g");
        group.Members.Select(m => m.Role).ShouldBe(
            [MemberRole.Type, MemberRole.Description, MemberRole.Extends, MemberRole.ChildToken, MemberRole.ChildGroup]);
        group.TypeText.ShouldBe("number");
        group.Description.ShouldBe("Sizes");
        group.ExtendsMember.ShouldNotBeNull();
    }

    [Fact]
    public void Spec_6_7_2_RootTokenPathIncludesRootSegment()
    {
        var document = TokenDocument.Load(
            "{\"accent\": {\"$type\": \"number\", \"$root\": {\"$value\": 1}, \"light\": {\"$value\": 2}}}");

        document.Errors.ShouldBeEmpty();
        var root = Node(document, "accent.$root");
        root.Kind.ShouldBe(NodeKind.Token);
        root.Path.ShouldBe("accent.$root");
        root.Holder!.Role.ShouldBe(MemberRole.RootToken);
        Node(document, "accent.light").Kind.ShouldBe(NodeKind.Token);
    }

    [Fact]
    public void Spec_5_1_CaseOnlyNamesAreDistinctTokens()
    {
        var document = TokenDocument.Load(
            "{\"font-size\": {\"$value\": 1, \"$type\": \"number\"}, \"FONT-SIZE\": {\"$value\": 2, \"$type\": \"number\"}}");

        Node(document, "font-size").RawValue!.Value.GetRawText().ShouldBe("1");
        Node(document, "FONT-SIZE").RawValue!.Value.GetRawText().ShouldBe("2");
    }

    [Fact]
    public void Spec_5_1_EscapedNameIsUnescapedInThePath()
    {
        var document = TokenDocument.Load("{\"a\\u0020b\": {\"$val\\u0075e\": 1, \"$type\": \"number\"}}");

        document.Errors.ShouldBeEmpty();
        Node(document, "a b").Kind.ShouldBe(NodeKind.Token);
    }

    [Theory]
    [InlineData("{\"base\": {\"$value\": 1, \"$type\": \"number\"}, \"alias\": {\"$ref\": \"#/base\"}}", "#/base")]
    [InlineData("{\"alias\": {\"$type\": \"color\", \"$description\": \"d\", \"$ref\": \"#/colors/blue/$value\"}}", "#/colors/blue/$value")]
    public void Spec_7_1_2_RefObjectIsRecordedAsAReferenceWithoutResolving(string json, string pointer)
    {
        var document = TokenDocument.Load(json);

        document.Errors.ShouldBeEmpty();
        var alias = Node(document, "alias");
        alias.Kind.ShouldBe(NodeKind.Reference);
        alias.Holder!.Role.ShouldBe(MemberRole.ChildRefObject);
        alias.RefText.ShouldBe(pointer);
        alias.RefMember!.Role.ShouldBe(MemberRole.Ref);
        alias.RawValue.ShouldBeNull();
    }

    [Fact]
    public void A_non_string_ref_without_value_is_a_group_whose_ref_is_an_unknown_property()
    {
        var document = TokenDocument.Load("{\"x\": {\"$ref\": 5}}");

        var x = Node(document, "x");
        x.Kind.ShouldBe(NodeKind.Group);
        x.Find("$ref")!.Role.ShouldBe(MemberRole.UnknownProperty);
        document.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.UnknownProperty]);
    }

    [Fact]
    public void Spec_5_2_OptionalPropertiesAreExposed()
    {
        var document = TokenDocument.Load(
            "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$description\": \"Boss speed \\u00E9\", \"$deprecated\": \"Use Enemy.Fast\", \"$extensions\": {\"org.tool\": {\"a\": [1, 2]}}}}");

        document.Errors.ShouldBeEmpty();
        var token = Node(document, "t");
        token.Description.ShouldBe("Boss speed \u00E9");
        token.TypeText.ShouldBe("number");
        var deprecation = token.Deprecation;
        deprecation.IsDeprecated.ShouldBeTrue();
        deprecation.Reason.ShouldBe("Use Enemy.Fast");
        deprecation.Origin.ShouldBeSameAs(token.Find("$deprecated"));
        var extensions = token.Extensions.ShouldNotBeNull();
        extensions.GetRawText().ShouldBe("{\"org.tool\": {\"a\": [1, 2]}}");
        extensions.Kind.ShouldBe(RawValueKind.Object);
        extensions.Type.ShouldBeNull();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void Spec_5_2_4_DeprecatedBooleanIsExposed(string flag, bool expected)
    {
        var document = TokenDocument.Load("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$deprecated\": " + flag + "}}");

        var deprecation = Node(document, "t").Deprecation;
        deprecation.IsDeprecated.ShouldBe(expected);
        deprecation.Reason.ShouldBeNull();
        deprecation.Origin.ShouldNotBeNull();
    }

    [Fact]
    public void A_token_with_no_deprecated_anywhere_is_not_deprecated()
    {
        var deprecation = Node(TokenDocument.Load("{\"g\": {\"t\": {\"$value\": 1, \"$type\": \"number\"}}}"), "g.t").Deprecation;

        deprecation.IsDeprecated.ShouldBeFalse();
        deprecation.Origin.ShouldBeNull();
    }

    [Fact]
    public void Spec_6_3_1_GroupDeprecationCascadesUnlessOverridden()
    {
        var document = TokenDocument.Load(
            "{\"old\": {\"$deprecated\": \"Use new\", \"$type\": \"number\", \"a\": {\"$value\": 1}, \"b\": {\"$value\": 2, \"$deprecated\": false}, \"inner\": {\"c\": {\"$value\": 3}}}}");

        document.Errors.ShouldBeEmpty();
        var groupFlag = Node(document, "old").Find("$deprecated");
        var a = Node(document, "old.a").Deprecation;
        (a.IsDeprecated, a.Reason).ShouldBe((true, "Use new"));
        a.Origin.ShouldBeSameAs(groupFlag);
        var c = Node(document, "old.inner.c").Deprecation;
        (c.IsDeprecated, c.Reason).ShouldBe((true, "Use new"));
        c.Origin.ShouldBeSameAs(groupFlag);
        var b = Node(document, "old.b").Deprecation;
        b.IsDeprecated.ShouldBeFalse();
        b.Origin.ShouldBeSameAs(Node(document, "old.b").Find("$deprecated"));
        (a.OriginPath, c.OriginPath, b.OriginPath).ShouldBe(("old", "old", "old.b"));
        Node(document, "old").Parent!.Deprecation.OriginPath.ShouldBeNull();
    }

    [Fact]
    public void Every_occurrence_of_a_duplicated_name_is_linked_both_ways_so_an_edit_can_see_the_duplicate()
    {
        var document = TokenDocument.Load("{\"a\": {\"$value\": 1}, \"b\": {\"$value\": 3}, \"a\": {\"$value\": 2, \"$value\": 4}}");

        var occurrences = document.Root!.Members.Where(m => m.Name == "a").ToArray();
        occurrences[1].Supersedes.ShouldBeSameAs(occurrences[0]);
        occurrences[0].Supersedes.ShouldBeNull();
        var values = Node(document, "a").Members.Where(m => m.Name == "$value").ToArray();
        values[1].Supersedes.ShouldBeSameAs(values[0]);
        document.Root.Find("b")!.Supersedes.ShouldBeNull();
    }

    [Fact]
    public void Spec_5_1_1_UnknownDollarMemberIsKeptRawAndIsNeverAToken()
    {
        var document = TokenDocument.Load(
            "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$foo\": [1, 2]}, \"$defs\": {\"x\": {\"$value\": 1, \"$type\": \"number\"}}}");

        var extra = document.GetExtraMembers("t").ShouldHaveSingleItem();
        (extra.Name, extra.Kind, extra.Value.GetRawText()).ShouldBe(("$foo", TokenMemberKind.UnknownProperty, "[1, 2]"));
        extra.Value.Type.ShouldBeNull();
        document.Root!.FindChild("$defs").ShouldBeNull();
        document.Root.Find("$defs")!.Node.ShouldBeNull();
        var defs = document.GetExtraMembers(string.Empty).ShouldHaveSingleItem();
        (defs.Name, defs.Kind).ShouldBe(("$defs", TokenMemberKind.UnknownProperty));
        Should.Throw<KeyNotFoundException>(() => document.GetExtraMembers("$defs.x"));
    }

    [Fact]
    public void Note_members_in_a_group_and_a_token_are_kept_raw_and_exposed()
    {
        var document = TokenDocument.Load(
            "{\"g\": {\"t\": {\"$value\": 1, \"$type\": \"number\", \"bar\": 5}, \"comment\": \"tuned for the boss fight\"}}");

        var groupNote = document.GetExtraMembers("g").ShouldHaveSingleItem();
        (groupNote.Name, groupNote.Kind, groupNote.Value.GetRawText()).ShouldBe(("comment", TokenMemberKind.Note, "\"tuned for the boss fight\""));
        groupNote.Value.Kind.ShouldBe(RawValueKind.String);
        var tokenNote = document.GetExtraMembers("g.t").ShouldHaveSingleItem();
        (tokenNote.Name, tokenNote.Kind, tokenNote.Value.GetRawText()).ShouldBe(("bar", TokenMemberKind.Note, "5"));
        Node(document, "g").Find("comment")!.Role.ShouldBe(MemberRole.NoteMember);
    }

    [Fact]
    public void Root_schema_is_listed_as_an_unknown_property_but_not_reported()
    {
        var document = TokenDocument.Load(
            "{\"$schema\": \"https://www.designtokens.org/schemas/2025.10/format.json\", \"t\": {\"$value\": 1, \"$type\": \"number\"}}");

        document.Errors.ShouldBeEmpty();
        var schema = document.GetExtraMembers(string.Empty).ShouldHaveSingleItem();
        (schema.Name, schema.Kind).ShouldBe(("$schema", TokenMemberKind.UnknownProperty));
    }

    [Fact]
    public void Extra_members_of_a_token_with_none_is_empty()
    {
        TokenDocument.Load("{\"t\": {\"$value\": 1, \"$type\": \"number\"}}").GetExtraMembers("t").ShouldBeEmpty();
    }

    [Fact]
    public void Extra_members_of_a_missing_path_throws()
    {
        var document = TokenDocument.Load("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"x\": {\"$value\": 2}}}");

        Should.Throw<KeyNotFoundException>(() => document.GetExtraMembers("missing"));
        Should.Throw<KeyNotFoundException>(() => document.GetExtraMembers("t.missing"));
        Should.Throw<KeyNotFoundException>(() => document.GetExtraMembers("t.x"));
        Should.Throw<KeyNotFoundException>(() => document.GetExtraMembers("t."));
        Should.Throw<ArgumentNullException>(() => document.GetExtraMembers(null!));
        Should.Throw<KeyNotFoundException>(() => TokenDocument.Load("{\"t\": ").GetExtraMembers(string.Empty));
    }

    // Value equality like RawTokenValue's: name (ordinal), kind and bytes, whichever document holds them.
    [Fact]
    public void Extra_members_from_different_documents_with_the_same_name_kind_and_text_are_equal()
    {
        var first = TokenDocument.Load("{\"g\": {\"comment\": \"x\", \"$foo\": [1, 2]}}").GetExtraMembers("g");
        var second = TokenDocument.Load("{\"h\": {\"$foo\": [1, 2], \"comment\": \"x\"}}").GetExtraMembers("h");
        var comparer = EqualityComparer<TokenMember>.Default;

        first[0].ShouldBeAssignableTo<IEquatable<TokenMember>>();
        comparer.Equals(first[0], second[1]).ShouldBeTrue("notes");
        comparer.Equals(first[1], second[0]).ShouldBeTrue("unknown properties");
        comparer.GetHashCode(first[0]).ShouldBe(comparer.GetHashCode(second[1]));
        first[0].Equals((object)second[1]).ShouldBeTrue();
        comparer.Equals(first[0], first[1]).ShouldBeFalse();
        comparer.Equals(first[0], TokenDocument.Load("{\"g\": {\"Comment\": \"x\"}}").GetExtraMembers("g")[0]).ShouldBeFalse("name case");
        comparer.Equals(first[0], TokenDocument.Load("{\"g\": {\"comment\": \"y\"}}").GetExtraMembers("g")[0]).ShouldBeFalse("text");
        comparer.Equals(first[0], new TokenMember("comment", TokenMemberKind.UnknownProperty, first[0].Value)).ShouldBeFalse("kind");
        comparer.Equals(default, default).ShouldBeTrue();
        first[0].Equals("comment").ShouldBeFalse();
        (first[0] == second[1]).ShouldBeTrue();
        (first[0] != second[1]).ShouldBeFalse();
        (first[0] == first[1]).ShouldBeFalse();
        (first[0] != first[1]).ShouldBeTrue();
    }

    [Fact]
    public void Spec_6_1_ValueAndChildrenKeepsTheTokenAndDoesNotListTheChildren()
    {
        var document = TokenDocument.Load("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"x\": {\"$value\": 2, \"$type\": \"number\"}}}");

        var token = Node(document, "t");
        token.Kind.ShouldBe(NodeKind.Token);
        token.RawValue!.Value.GetRawText().ShouldBe("1");
        var child = token.Find("x")!.Node.ShouldNotBeNull();
        child.IsAddressable.ShouldBeFalse();
        document.FindNode("t.x").ShouldBeNull();
    }

    [Fact]
    public void A_name_that_no_path_can_reach_is_kept_but_not_addressable()
    {
        var document = TokenDocument.Load(
            "{\"a.b\": {\"c\": {\"$value\": 1, \"$type\": \"number\"}}, \"\": {\"$value\": 2, \"$type\": \"number\"}}");

        var dotted = document.Root!.Find("a.b")!.Node.ShouldNotBeNull();
        dotted.IsAddressable.ShouldBeFalse();
        dotted.Find("c")!.Node!.IsAddressable.ShouldBeFalse();
        document.Root.Find(string.Empty)!.Node!.IsAddressable.ShouldBeFalse();
    }

    private static ObjectNode Node(TokenDocument document, string path) =>
        document.FindNode(path).ShouldNotBeNull($"no addressable node at '{path}'");
}

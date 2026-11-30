using System;
using System.Linq;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// The error kinds the document tree reports (T02.2.1 to T02.2.5): each with its path (the enclosing token or group;
/// the empty string for the root object), kind, line, column, and the severity its class gives in lenient and
/// <c>Strict</c> mode (object model section 5): Error in both modes, Violation a warning that <c>Strict</c> makes an
/// error, Advisory a warning in both. Loading never throws, and the bytes are kept in both modes.
/// </summary>
public sealed class TreeErrorKindTests
{
    private const TokenErrorSeverity Error = TokenErrorSeverity.Error;
    private const TokenErrorSeverity Warning = TokenErrorSeverity.Warning;

    [Fact]
    public void Spec_4_DuplicateMemberLastWinsWithWarning()
    {
        const string Json = "{\n  \"Speed\": {\"$value\": 1, \"$type\": \"number\"},\n  \"Speed\": {\"$value\": 2, \"$type\": \"number\"}\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.DuplicateKey, path: "", line: 3, column: 3, Warning, Error);

        document.FindNode("Speed")!.RawValue!.Value.GetRawText().ShouldBe("2");
        document.Errors[0].Message.ShouldContain("line 2, column 3", Case.Sensitive);
    }

    [Fact]
    public void Duplicate_value_in_a_token_is_reported_at_the_token_and_the_last_is_used()
    {
        const string Json = "{\n  \"t\": {\n    \"$type\": \"number\",\n    \"$value\": 1,\n    \"$value\": 2\n  }\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.DuplicateKey, path: "t", line: 5, column: 5, Warning, Error);

        var token = document.FindNode("t")!;
        token.RawValue!.Value.GetRawText().ShouldBe("2");
        var first = token.Members.First(m => m.Name == "$value");
        first.SupersededBy.ShouldBeSameAs(token.ValueMember);
        first.Effective.ShouldBeSameAs(token.ValueMember);
    }

    [Fact]
    public void Duplicate_member_inside_a_value_is_reported_at_the_token()
    {
        const string Json = "{\n  \"t\": {\n    \"$type\": \"dimension\",\n    \"$value\": {\"value\": 1, \"unit\": \"px\", \"value\": 2}\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.DuplicateKey, path: "t", line: 4, column: 42, Warning, Error);
    }

    [Fact]
    public void Each_superseded_duplicate_is_reported_at_the_occurrence_that_replaces_it()
    {
        var document = TokenDocument.Load("{\"a\": 1, \"a\": 2, \"a\": 3}");

        var duplicates = document.Errors.Where(e => e.Kind == TokenErrorKind.DuplicateKey).ToArray();
        duplicates.Select(e => (e.Line, e.Column)).ToArray().ShouldBe(new[] { (1, 10), (1, 18) });
        duplicates[0].Message.ShouldContain("line 1, column 2", Case.Sensitive);
        duplicates[1].Message.ShouldContain("line 1, column 10", Case.Sensitive);
    }

    [Fact]
    public void Names_are_compared_after_unescaping_for_duplicates()
    {
        var document = TokenDocument.Load("{\"t\": {\"$value\": 1, \"$type\": \"number\"}, \"\\u0074\": {\"$value\": 2, \"$type\": \"number\"}}");

        document.Errors.ShouldHaveSingleItem().Kind.ShouldBe(TokenErrorKind.DuplicateKey);
        document.FindNode("t")!.RawValue!.Value.GetRawText().ShouldBe("2");
    }

    [Theory]
    [InlineData("a.b")]
    [InlineData("a{b")]
    [InlineData("a}b")]
    public void Spec_5_1_1_NameWithBraceOrPeriodIsReported(string name)
    {
        var json = "{\n  \"g\": {\n    \"" + name + "\": {\"$value\": 1, \"$type\": \"number\"}\n  }\n}";

        ShouldReportOne(json, TokenErrorKind.InvalidName, path: "g", line: 3, column: 5, Error, Error);
    }

    [Fact]
    public void Spec_5_1_CaseOnlyNamesRaiseWarning_and_CaseOnlyNamesAllowedUnderStrict()
    {
        const string Json = "{\n  \"Speed\": {\"$value\": 1, \"$type\": \"number\"},\n  \"speed\": {\"$value\": 2, \"$type\": \"number\"}\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.CaseOnlyNameCollision, path: "", line: 3, column: 3, Warning, Warning);

        document.Errors[0].Message.ShouldContain("Speed", Case.Sensitive);
        document.Errors[0].Message.ShouldContain("speed", Case.Sensitive);
    }

    [Fact]
    public void Spec_5_1_EmptyNameRaisesWarning()
    {
        const string Json = "{\n  \"g\": {\n    \"\": {\"$value\": 1, \"$type\": \"number\"}\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.EmptyName, path: "g", line: 3, column: 5, Warning, Warning);
    }

    [Fact]
    public void Spec_6_1_ValueAndChildrenIsReported()
    {
        const string Json = "{\n  \"t\": {\n    \"$value\": 1,\n    \"$type\": \"number\",\n    \"x\": {\"$value\": 2, \"$type\": \"number\"}\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.ValueAndChildren, path: "t", line: 5, column: 5, Error, Error);
    }

    [Fact]
    public void A_ref_object_with_a_child_is_ValueAndChildren()
    {
        ShouldReportOne("{\"r\": {\"$ref\": \"#/a\", \"x\": {}}}", TokenErrorKind.ValueAndChildren, path: "r", line: 1, column: 23, Error, Error);
    }

    [Fact]
    public void Spec_6_2_RootWithoutValueIsReported()
    {
        const string Json = "{\n  \"accent\": {\n    \"$root\": {\"$type\": \"number\"}\n  }\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.InvalidRootToken, path: "accent.$root", line: 3, column: 5, Error, Error);

        document.FindNode("accent.$root").ShouldBeNull();
    }

    [Fact]
    public void Spec_6_2_RootWithChildrenIsReported()
    {
        const string Json = "{\n  \"accent\": {\n    \"$root\": {\n      \"$value\": 1,\n      \"$type\": \"number\",\n      \"x\": {\"$value\": 2, \"$type\": \"number\"}\n    }\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.InvalidRootToken, path: "accent.$root", line: 6, column: 7, Error, Error);
    }

    [Fact]
    public void Spec_6_2_RootThatIsNotAnObjectIsReported()
    {
        ShouldReportOne("{\n  \"a\": {\n    \"$root\": 5\n  }\n}", TokenErrorKind.InvalidRootToken, path: "a", line: 3, column: 5, Error, Error);
    }

    [Fact]
    public void Spec_6_1_RootWithValueIsReported()
    {
        var document = ShouldReportOne("{\n  \"$value\": 1,\n  \"$type\": \"number\"\n}", TokenErrorKind.InvalidRootToken, path: "", line: 2, column: 3, Error, Error);

        document.Root!.Kind.ShouldBe(NodeKind.Group);
    }

    [Fact]
    public void Spec_6_5_IncompleteTokenRaisesWarning()
    {
        ShouldReportOne("{\n  \"t\": {\n    \"$type\": \"number\"\n  }\n}", TokenErrorKind.IncompleteToken, path: "t", line: 2, column: 3, Warning, Warning);
    }

    [Fact]
    public void Legacy_value_and_type_members_are_an_incomplete_token_and_two_notes()
    {
        foreach (var strict in new[] { false, true })
        {
            var document = Load("{\n  \"t\": {\"value\": 1, \"type\": \"number\"}\n}", strict);

            document.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe(
            [
                (TokenErrorKind.IncompleteToken, "t", 2, 3),
                (TokenErrorKind.InvalidMember, "t", 2, 9),
                (TokenErrorKind.InvalidMember, "t", 2, 21),
            ]);
        }
    }

    [Theory]
    [InlineData("{\"g\": {\"$description\": \"Intentionally empty\"}}")]
    [InlineData("{\"g\": {\"$deprecated\": true}}")]
    [InlineData("{\"g\": {}}")]
    [InlineData("{\"g\": {\"$type\": \"color\", \"$extends\": \"{base}\"}}")]
    [InlineData("{\"$type\": \"number\"}")]
    public void Spec_6_5_EmptyGroupWithDescriptionRaisesNoWarning(string json)
    {
        Load(json, strict: false).Errors.ShouldBeEmpty();
        Load(json, strict: true).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Note_member_in_a_group_is_InvalidMember_naming_description_and_extensions()
    {
        const string Json = "{\n  \"g\": {\n    \"t\": {\"$value\": 1, \"$type\": \"number\"},\n    \"comment\": \"tuned for the boss fight\"\n  }\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.InvalidMember, path: "g", line: 4, column: 5, Warning, Error);

        document.Errors[0].Message.ShouldContain("$description", Case.Sensitive);
        document.Errors[0].Message.ShouldContain("$extensions", Case.Sensitive);
        document.Errors[0].Message.ShouldContain("5.2.1", Case.Sensitive);
        document.Errors[0].Message.ShouldContain("5.2.3", Case.Sensitive);
    }

    [Fact]
    public void Note_member_in_a_token_is_InvalidMember()
    {
        const string Json = "{\n  \"t\": {\n    \"$value\": 1,\n    \"$type\": \"number\",\n    \"bar\": \"x\"\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.InvalidMember, path: "t", line: 5, column: 5, Warning, Error);
    }

    [Fact]
    public void Array_member_in_the_root_group_is_InvalidMember()
    {
        ShouldReportOne("{\"list\": [1, 2]}", TokenErrorKind.InvalidMember, path: "", line: 1, column: 2, Warning, Error);
    }

    [Fact]
    public void Spec_5_1_1_DollarPrefixedNameIsReported()
    {
        const string Json = "{\n  \"t\": {\n    \"$value\": 1,\n    \"$type\": \"number\",\n    \"$foo\": true\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.UnknownProperty, path: "t", line: 5, column: 5, Warning, Error);
    }

    [Fact]
    public void Dollar_key_with_a_token_shaped_value_is_an_unknown_property_not_a_token()
    {
        ShouldReportOne("{\"$foo\": {\"$value\": 1, \"$type\": \"number\"}}", TokenErrorKind.UnknownProperty, path: "", line: 1, column: 2, Warning, Error);
    }

    [Theory]
    [InlineData("{\"g\": {\"$schema\": \"x\", \"t\": {\"$value\": 1, \"$type\": \"number\"}}}", "g", 8)]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$extends\": \"{g}\"}}", "t", 40)]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$root\": {\"$value\": 2}}}", "t", 40)]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$root\": {\"$type\": \"number\", \"x\": \"n\", \"a.b\": {}}}}", "t", 40)]
    [InlineData("{\"g\": {\"$foo\": 1, \"t\": {\"$value\": 1, \"$type\": \"number\"}}}", "g", 8)]
    public void Property_not_defined_for_its_position_is_UnknownProperty(string json, string path, int column)
    {
        ShouldReportOne(json, TokenErrorKind.UnknownProperty, path, line: 1, column, Warning, Error);
    }

    [Fact]
    public void Spec_5_1_1_RootSchemaMemberAcceptedUnderStrict()
    {
        const string Json = "{\"$schema\": \"https://www.designtokens.org/schemas/2025.10/format.json\", \"t\": {\"$value\": 1, \"$type\": \"number\"}}";

        Load(Json, strict: false).Errors.ShouldBeEmpty();
        Load(Json, strict: true).Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"$description\": 5", 21)]
    [InlineData("\"$deprecated\": 1", 20)]
    [InlineData("\"$deprecated\": {\"reason\": \"x\"}", 20)]
    [InlineData("\"$extensions\": \"x\"", 20)]
    public void Spec_5_2_PropertyWithTheWrongJsonKindIsReportedAndTheValueStillReads(string member, int column)
    {
        var json = "{\n  \"t\": {\n    \"$value\": 1,\n    \"$type\": \"number\",\n    " + member + "\n  }\n}";

        var document = ShouldReportOne(json, TokenErrorKind.InvalidPropertyValue, path: "t", line: 5, column, Error, Error);

        document.FindNode("t")!.RawValue!.Value.GetRawText().ShouldBe("1");
    }

    [Fact]
    public void Spec_6_8_ReservedNameUsedAsTokenIsReported()
    {
        ShouldReportOne("{\"$description\": {\"$value\": 1, \"$type\": \"number\"}}", TokenErrorKind.InvalidPropertyValue, path: "", line: 1, column: 18, Error, Error);
    }

    [Fact]
    public void Escaped_unpaired_surrogate_in_a_name_is_InvalidUtf8_at_the_enclosing_group()
    {
        const string Json = "{\n  \"g\": {\n    \"\\ud800\": {\"$value\": 1, \"$type\": \"number\"},\n    \"ok\": {\"$value\": 2, \"$type\": \"number\"}\n  }\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.InvalidUtf8, path: "g", line: 3, column: 5, Error, Error);

        document.FindNode("g.ok").ShouldNotBeNull();
    }

    [Fact]
    public void Escaped_unpaired_surrogate_in_type_is_InvalidUtf8_at_the_token()
    {
        const string Json = "{\n  \"t\": {\n    \"$value\": 1,\n    \"$type\": \"\\ud800\"\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.InvalidUtf8, path: "t", line: 4, column: 14, Error, Error);
    }

    [Fact]
    public void Escaped_unpaired_surrogate_in_an_alias_value_is_InvalidUtf8_at_the_token()
    {
        const string Json = "{\n  \"t\": {\n    \"$type\": \"number\",\n    \"$value\": \"{\\ud800}\"\n  }\n}";

        ShouldReportOne(Json, TokenErrorKind.InvalidUtf8, path: "t", line: 4, column: 15, Error, Error);
    }

    [Fact]
    public void Escaped_unpaired_surrogate_in_description_is_InvalidUtf8_at_the_token()
    {
        const string Json = "{\n  \"t\": {\n    \"$value\": 1,\n    \"$type\": \"number\",\n    \"$description\": \"\\ud800\"\n  }\n}";

        var document = ShouldReportOne(Json, TokenErrorKind.InvalidUtf8, path: "t", line: 5, column: 21, Error, Error);

        document.FindNode("t")!.Description.ShouldBeNull();
    }

    // Every other place the tree unescapes a string: each would throw out of Load if the reader's exception escaped.
    [Theory]
    [InlineData("{\"t\": {\"$ref\": \"\\ud800\"}}", "t")]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$deprecated\": \"\\ud800\"}}", "t")]
    [InlineData("{\"t\": {\"$type\": \"fontFamily\", \"$value\": \"\\ud800\"}}", "t")]
    [InlineData("{\"g\": {\"$type\": \"\\ud800\", \"t\": {\"$value\": 1}}}", "g")]
    [InlineData("{\"$description\": \"\\ud800\"}", "")]
    [InlineData("{\"t\": {\"$type\": \"dimension\", \"$value\": {\"\\ud800\": 1}}}", "t")]
    [InlineData("{\"t\": {\"$type\": \"shadow\", \"$value\": [{\"\\ud800\": 1}]}}", "t")]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$extensions\": {\"\\ud800\": 1}}}", "t")]
    public void Escaped_unpaired_surrogate_anywhere_the_tree_unescapes_is_InvalidUtf8_at_its_token_or_group(string json, string path)
    {
        var column = json.IndexOf("\"\\ud800", StringComparison.Ordinal) + 1;

        ShouldReportOne(json, TokenErrorKind.InvalidUtf8, path, line: 1, column, Error, Error);
    }

    [Theory]
    [InlineData("{\"\\\\ud800\": {}, \"\\ud800\": {}}", "")]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$extensions\": {\"\\\\ud800\": 1, \"\\ud800\": 2}}}", "t")]
    public void A_name_with_an_escaped_unpaired_surrogate_is_no_duplicate_of_a_name_spelled_like_its_escape(string json, string path)
    {
        var column = json.IndexOf("\"\\ud800", StringComparison.Ordinal) + 1;

        ShouldReportOne(json, TokenErrorKind.InvalidUtf8, path, line: 1, column, Error, Error);
    }

    // D-07 compares names after unescaping, and both spellings unescape to the same lone U+D800.
    [Fact]
    public void Two_spellings_of_one_escaped_unpaired_surrogate_name_are_duplicates()
    {
        const string Json = "{\"\\ud800\": {}, \"\\uD800\": {}}";

        foreach (var strict in new[] { false, true })
        {
            var duplicate = strict ? Error : Warning;
            Load(Json, strict).Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(
            [
                (TokenErrorKind.InvalidUtf8, Error, (string?)"", 1, 2),
                (TokenErrorKind.InvalidUtf8, Error, "", 1, 16),
                (TokenErrorKind.DuplicateKey, duplicate, "", 1, 16),
            ]);
        }
    }

    // A $root in a token is raw content of that token, so what is still reported inside it belongs to the token.
    [Fact]
    public void Findings_kept_inside_a_root_member_of_a_token_carry_the_tokens_path()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"$root\": {/* c */ \"x\": 1, \"x\": 2}}}";
        var comment = Json.IndexOf("/*", StringComparison.Ordinal) + 1;
        var duplicate = Json.LastIndexOf("\"x\"", StringComparison.Ordinal) + 1;

        Load(Json, strict: false).Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.UnknownProperty, (string?)"t", 1, 40),
            (TokenErrorKind.DuplicateKey, "t", 1, duplicate),
        ]);
        Load(Json, strict: true).Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe(
        [
            (TokenErrorKind.UnknownProperty, (string?)"t", 1, 40),
            (TokenErrorKind.StrictJsonViolation, "t", 1, comment),
            (TokenErrorKind.DuplicateKey, "t", 1, duplicate),
        ]);
    }

    [Fact]
    public void Errors_found_out_of_order_are_listed_in_source_order()
    {
        foreach (var strict in new[] { false, true })
        {
            var document = Load("{\n  \"comment\": \"x\" /* c */,\n  \"g\": {\"$foo\": 1}\n}", strict);

            var expected = strict
                ? new[] { (TokenErrorKind.InvalidMember, (string?)"", 2, 3), (TokenErrorKind.StrictJsonViolation, "", 2, 18), (TokenErrorKind.UnknownProperty, "g", 3, 9) }
                : [(TokenErrorKind.InvalidMember, "", 2, 3), (TokenErrorKind.UnknownProperty, "g", 3, 9)];
            document.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe(expected);
        }
    }

    // An object no path reaches is raw content: only the finding that says why stays, on its parent (QA B2).
    [Fact]
    public void Findings_inside_a_group_with_an_invalid_name_are_dropped_so_none_lands_on_a_real_token()
    {
        const string Json = "{\"a\": {\"b\": {\"$value\": 1, \"$type\": \"number\"}}, \"a.b\": {\"$value\": 2, \"$type\": \"number\", \"$description\": 5}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.InvalidName, Error, Error, "", Column(Json, "\"a.b\"")));
    }

    [Fact]
    public void Findings_inside_an_object_with_the_empty_name_are_dropped()
    {
        const string Json = "{\"\": {\"$value\": 1, \"$type\": \"number\", \"$description\": 5, \"note\": 1}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.EmptyName, Warning, Warning, "", 2));
    }

    [Fact]
    public void Findings_inside_a_superseded_duplicate_are_dropped_and_the_effective_token_is_clean()
    {
        const string Json = "{\"a\": {\"$value\": 1, \"$type\": \"number\", \"$description\": 5}, \"a\": {\"$value\": 2, \"$type\": \"number\"}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.DuplicateKey, Warning, Error, "", LastColumn(Json, "\"a\"")));
    }

    [Fact]
    public void Findings_nested_inside_a_superseded_duplicate_group_are_dropped()
    {
        const string Json = "{\"g\": {\"x\": {\"$value\": 1, \"$type\": \"number\", \"$description\": 5}}, \"g\": {\"y\": {\"$value\": 2, \"$type\": \"number\"}}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.DuplicateKey, Warning, Error, "", LastColumn(Json, "\"g\"")));
    }

    [Fact]
    public void Findings_inside_an_escaped_surrogate_name_do_not_land_on_the_name_spelled_like_its_escape()
    {
        const string Json = "{\"\\\\ud800\": {\"$value\": 1, \"$type\": \"number\"}, \"\\ud800\": {\"$value\": 2, \"$type\": \"number\", \"$description\": 5}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.InvalidUtf8, Error, Error, "", Column(Json, "\"\\ud800")));
    }

    [Fact]
    public void Findings_inside_a_child_of_a_token_are_dropped()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"c\": {\"$value\": 2, \"$description\": 5, \"n\": 1, \"$foo\": 1}}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.ValueAndChildren, Error, Error, "t", Column(Json, "\"c\"")));
    }

    [Fact]
    public void A_child_group_of_a_token_that_looks_incomplete_is_only_ValueAndChildren()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"c\": {\"$type\": \"number\"}}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.ValueAndChildren, Error, Error, "t", Column(Json, "\"c\"")));
    }

    [Fact]
    public void Findings_inside_an_invalid_root_are_dropped_and_InvalidRootToken_keeps_the_root_path()
    {
        const string Json = "{\"accent\": {\"$root\": {\"$type\": \"number\", \"n\": 1, \"$foo\": 1, \"$description\": 5}}}";

        ShouldReportInBothModes(Json, (TokenErrorKind.InvalidRootToken, Error, Error, "accent.$root", Column(Json, "\"$root\"")));
    }

    [Fact]
    public void Lexical_findings_inside_raw_content_are_kept_with_the_nearest_addressable_path()
    {
        const string Json = "{\"g\": {\"a\": {/* c */ \"$value\": 1, \"$description\": \"\\ud800\", \"x\": 1, \"x\": 2}, \"a\": {\"$value\": 2, \"$type\": \"number\"}}}";
        var comment = Column(Json, "/*");
        var surrogate = Column(Json, "\"\\ud800");
        var duplicateX = LastColumn(Json, "\"x\"");
        var duplicateA = LastColumn(Json, "\"a\"");

        ShouldReport(Json, strict: false,
            (TokenErrorKind.InvalidUtf8, Error, "g", 1, surrogate),
            (TokenErrorKind.DuplicateKey, Warning, "g", 1, duplicateX),
            (TokenErrorKind.DuplicateKey, Warning, "g", 1, duplicateA));
        ShouldReport(Json, strict: true,
            (TokenErrorKind.StrictJsonViolation, Error, "g", 1, comment),
            (TokenErrorKind.InvalidUtf8, Error, "g", 1, surrogate),
            (TokenErrorKind.DuplicateKey, Error, "g", 1, duplicateX),
            (TokenErrorKind.DuplicateKey, Error, "g", 1, duplicateA));
    }

    [Fact]
    public void A_comment_two_levels_inside_a_child_of_a_token_carries_the_tokens_path()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"c\": {\"d\": {/* c */}}}}";
        var child = Column(Json, "\"c\"");

        ShouldReport(Json, strict: false, (TokenErrorKind.ValueAndChildren, Error, "t", 1, child));
        ShouldReport(Json, strict: true,
            (TokenErrorKind.ValueAndChildren, Error, "t", 1, child),
            (TokenErrorKind.StrictJsonViolation, Error, "t", 1, Column(Json, "/*")));
    }

    // Spec 5.1.1: a name beginning with $ is a property, however it is spelled (QA S3).
    [Fact]
    public void An_escaped_dollar_name_with_an_unpaired_surrogate_is_an_unknown_property_not_a_child()
    {
        const string Json = "{\"t\": {\"$value\": 1, \"$type\": \"number\", \"\\u0024\\ud800\": {}}}";
        var column = Column(Json, "\"\\u0024");

        foreach (var strict in new[] { false, true })
        {
            ShouldReport(Json, strict,
                (TokenErrorKind.InvalidUtf8, Error, "t", 1, column),
                (TokenErrorKind.UnknownProperty, strict ? Error : Warning, "t", 1, column));
        }
    }

    private static int Column(string json, string text) => json.IndexOf(text, StringComparison.Ordinal) + 1;

    private static int LastColumn(string json, string text) => json.LastIndexOf(text, StringComparison.Ordinal) + 1;

    private static void ShouldReportInBothModes(
        string json, (TokenErrorKind Kind, TokenErrorSeverity Lenient, TokenErrorSeverity Strict, string Path, int Column) expected)
    {
        ShouldReport(json, strict: false, (expected.Kind, expected.Lenient, expected.Path, 1, expected.Column));
        ShouldReport(json, strict: true, (expected.Kind, expected.Strict, expected.Path, 1, expected.Column));
    }

    // The exact list, and every path a finding carries reaches its token or group (QA B2), except InvalidRootToken's
    // "<group>.$root", which names a $root that is not a token.
    private static void ShouldReport(
        string json, bool strict, params (TokenErrorKind Kind, TokenErrorSeverity Severity, string? Path, int Line, int Column)[] expected)
    {
        var document = Load(json, strict);
        var mode = strict ? "Strict" : "lenient";

        document.Errors.Select(e => (e.Kind, e.Severity, e.Path, e.Line, e.Column)).ShouldBe(expected, mode);
        PathsShouldBeAddressable(document);
    }

    // Also checks the node a path reaches is the one the finding came from (QA N-c): the finding's position lies between
    // the key that holds that node (findings about an object sit there) and its closing brace.
    internal static void PathsShouldBeAddressable(TokenDocument document)
    {
        var source = document.Source.ToArray();
        var contentStart = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;
        foreach (var error in document.Errors)
        {
            if (error.Path is null || error.Kind == TokenErrorKind.InvalidRootToken)
            {
                continue;
            }

            var node = document.FindNode(error.Path).ShouldNotBeNull($"{error.Kind} at '{error.Path}'");
            var first = TextPosition.FromOffset(source, contentStart, node.Holder?.KeySpan.Start ?? node.Span.Start);
            var last = TextPosition.FromOffset(source, contentStart, node.Span.End - 1);
            var at = (error.Line, error.Column);
            (Compare(first, at) <= 0 && Compare(at, last) <= 0).ShouldBeTrue(
                $"{error.Kind} at '{error.Path}' {at} lies outside that node, {first} to {last}");
            if (error.Kind is TokenErrorKind.InvalidMember or TokenErrorKind.UnknownProperty)
            {
                document.GetExtraMembers(error.Path).ShouldNotBeEmpty($"{error.Kind} at '{error.Path}'");
            }
        }
    }

    private static int Compare((int Line, int Column) a, (int Line, int Column) b) =>
        a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Column.CompareTo(b.Column);

    private static TokenDocument Load(string json, bool strict) =>
        TokenDocument.Load(json, new TokenLoadOptions { Strict = strict });

    // Loads in both modes; each reports exactly one error, the expected one. Returns the lenient document.
    private static TokenDocument ShouldReportOne(
        string json, TokenErrorKind kind, string path, int line, int column, TokenErrorSeverity lenient, TokenErrorSeverity strict)
    {
        var input = Bytes.Utf8(json);
        TokenDocument? first = null;
        foreach (var isStrict in new[] { false, true })
        {
            var document = TokenDocument.Load(input, new TokenLoadOptions { Strict = isStrict });
            var mode = isStrict ? "Strict" : "lenient";

            document.Errors.Select(e => $"{e.Kind} {e.Severity} path={e.Path ?? "(none)"} {e.Line}:{e.Column}")
                .ShouldBe([$"{kind} {(isStrict ? strict : lenient)} path={path} {line}:{column}"], mode);
            document.Errors[0].Message.ShouldNotBeNullOrWhiteSpace(mode);
            document.Source.ToArray().ShouldBe(input, mode);
            first ??= document;
        }

        return first!;
    }
}

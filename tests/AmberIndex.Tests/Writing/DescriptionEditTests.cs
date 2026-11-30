using System;
using System.Collections.Generic;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// <c>$description</c> edits (F03.2; design "Value edits ... and the same for <c>$description</c>"): changing one
/// replaces only its string, adding one writes a new member formatted like its neighbours (F03.4), and removing one takes
/// its member, comma and line, leaving every other byte as it was.
/// </summary>
public sealed class DescriptionEditTests
{
    private const string Escaped = "Says \"run\"\tnow \\ é \U0001F600\nline two \u0001";

    private static readonly Dictionary<string, Func<TokenDocument, TokenEditResult>> Pairs = new(StringComparer.Ordinal)
    {
        ["set-description"] = d => d.SetDescription("Enemy.Speed", Escaped),
        ["remove-description"] = d => d.SetDescription("Enemy.Speed", null),
        ["remove-description-first"] = d => d.SetDescription("Enemy", null),
        ["add-description-token"] = d => d.SetDescription("Enemy.Spread", "Bullet spread."),
        ["add-description-group"] = d => d.SetDescription("Enemy", "Enemy tuning."),
        ["add-description-inline"] = d => d.SetDescription("Enemy.Speed", "Walk."),
    };

    public static TheoryData<string> PairNames { get; } = new(Pairs.Keys);

    public static TheoryData<string, string> LfPairVariants { get; } = EditPairs.WithVariants(
        ["set-description", "remove-description", "remove-description-first", "add-description-group", "add-description-inline"]);

    [Theory]
    [MemberData(nameof(PairNames))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string name) => EditPairs.Check(name, Pairs[name]);

    [Theory]
    [MemberData(nameof(LfPairVariants))]
    public void Edit_pair_keeps_its_line_endings_bom_and_indentation(string name, string variant)
    {
        var (before, after) = EditPairs.Variant(name, variant);

        EditPairs.Check($"{name} ({variant})", before, after, Pairs[name]);
    }

    [Fact]
    public void Changing_a_description_replaces_only_its_string()
    {
        var before = EditPairs.Before("set-description");
        var document = TokenDocument.Load(before);
        var span = document.FindNode("Enemy.Speed")!.DescriptionMember!.ValueSpan;

        document.SetDescription("Enemy.Speed", "Run speed.").Applied.ShouldBeTrue();

        EditAssert.ConfinedTo(before, document.ToUtf8Bytes(), span.Start, span.Length, Bytes.Utf8("\"Run speed.\""));
        document.FindNode("Enemy.Speed")!.Description.ShouldBe("Run speed.");
    }

    [Fact]
    public void Escaped_description_reads_back_as_the_text_that_was_set()
    {
        var document = TokenDocument.Load(EditPairs.Before("set-description"));

        document.SetDescription("Enemy.Speed", Escaped).Applied.ShouldBeTrue();

        document.FindNode("Enemy.Speed")!.Description.ShouldBe(Escaped);
    }

    [Theory]
    [InlineData("{\"$type\": \"number\"}", "", "{\"$type\": \"number\", \"$description\": \"All tokens.\"}")]
    [InlineData("{}", "", "{\n  \"$description\": \"All tokens.\"\n}")]
    [InlineData("{\"r\": {\"$type\": \"number\", \"$ref\": \"#/a\"}}", "r", "{\"r\": {\"$type\": \"number\", \"$ref\": \"#/a\", \"$description\": \"All tokens.\"}}")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}}", "g", "{\"g\": {\"$description\": \"All tokens.\", \"a\": {\"$value\": 1}}}")]
    [InlineData("{\"g\": {\"$description\": 5}}", "g", "{\"g\": {\"$description\": \"All tokens.\"}}")]
    public void Description_is_set_on_the_root_a_group_or_a_ref_token(string json, string path, string expected)
    {
        var document = TokenDocument.Load(json);

        document.SetDescription(path, "All tokens.").Applied.ShouldBeTrue();

        document.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1, \"$description\": \"Same.\"}}", "Same.")]
    [InlineData("{\"a\": {\"$value\": 1, \"$description\": \"S\\u0061me.\"}}", "Same.")]
    [InlineData("{\"a\": {\"$value\": 1}}", null)]
    public void Setting_the_current_description_changes_nothing(string json, string? description)
    {
        var document = TokenDocument.Load(json);
        var root = document.Root;

        document.SetDescription("a", description).Applied.ShouldBeTrue();

        document.ToString().ShouldBe(json);
        document.Version.ShouldBe(0);
        document.Root.ShouldBeSameAs(root);
    }

    [Theory]
    [InlineData("a.b")]
    [InlineData("A")]
    [InlineData("a.$value")]
    [InlineData("a..b")]
    public void Unknown_or_malformed_path_is_refused(string path)
    {
        var document = TokenDocument.Load("{\"a\": {\"$value\": 1}}");

        var error = EditAssert.Refused(document, d => d.SetDescription(path, "x"), TokenErrorKind.PathNotFound);

        error.Path.ShouldBe(path);
        error.Message.ShouldContain($"'{path}'", Case.Sensitive);
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1, \"$description\": \"x\", \"$description\": \"y\"}}", "a")]
    [InlineData("{\"g\": {\"a\": {\"$value\": 1}}, \"g\": {\"a\": {\"$value\": 2}}}", "g.a")]
    public void Description_of_a_duplicated_path_or_member_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetDescription(path, "z"), TokenErrorKind.DuplicateKey).Path.ShouldBe(path);
        EditAssert.Refused(document, d => d.SetDescription(path, null), TokenErrorKind.DuplicateKey);
    }

    [Fact]
    public void Description_with_an_unpaired_surrogate_is_refused()
    {
        var document = TokenDocument.Load("{\"a\": {\"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetDescription("a", "bad \uD800 text"), TokenErrorKind.InvalidUtf8).Path.ShouldBe("a");
    }

    [Fact]
    public void A_document_that_cannot_be_read_refuses_with_its_load_error()
    {
        var document = TokenDocument.Load("{\"a\": ");

        EditAssert.Refused(document, d => d.SetDescription("a", "x"), TokenErrorKind.MalformedJson).ShouldBeSameAs(document.Errors[0]);
    }

    [Fact]
    public void Null_path_throws_ArgumentNullException()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.SetDescription(null!, "x")).ParamName.ShouldBe("path");
    }
}

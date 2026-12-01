using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// F05.6 (T05.6.1): <see cref="TokenDocument.UpdateFrom(TokenDocument, TokenUpdateOptions)"/> updates a hand-formatted
/// file from another document (what a generated <c>Update</c> builds from an object): only differing values change, a
/// missing token is added in the file's style, tokens the source lacks are kept unless asked, references are kept unless
/// asked, the result says what changed, and it all applies as one edit or not at all.
/// </summary>
public sealed class UpdateFromTests
{
    private const string File = """
        {
          // tuned by hand
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Base": { "$value": 100 },
            "Range": { "$value": "{Enemy.Base}" },
            "Legacy": { "$value": 7 }
          }
        }

        """;

    private static TokenDocument Source(double speed, double range, bool health = false) => new TokenDocumentBuilder()
        .Token("Enemy.Speed", speed).Token("Enemy.Base", 100).Token("Enemy.Range", range)
        .Token(health ? "Enemy.Health" : "Enemy.Speed2", 300).Build();

    [Fact]
    public void Only_differing_values_change_and_a_missing_token_is_added_in_the_file_s_style()
    {
        var document = TokenDocument.Load(File);

        var result = document.UpdateFrom(Source(140, 999, health: true));

        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Changed.ShouldBe(["Enemy.Speed"]);
        result.Added.ShouldBe(["Enemy.Health"]);
        result.Removed.ShouldBeEmpty();
        document.Version.ShouldBe(1);
        document.ToString().ShouldBe(File.Replace("\r\n", "\n")
            .Replace("{ \"$value\": 120 }", "{ \"$value\": 140 }")
            .Replace("\"Legacy\": { \"$value\": 7 }", "\"Legacy\": { \"$value\": 7 },\n    \"Health\": { \"$type\": \"number\", \"$value\": 300 }"));
    }

    // An integer the source writes with more digits than a double holds keeps every digit, and is edited even when the
    // file's integer reads as the same double.
    [Theory]
    [InlineData("1")]
    [InlineData("9007199254740992")]
    public void An_integer_beyond_a_double_keeps_every_digit(string current)
    {
        var document = TokenDocument.Load("{\"Big\": {\"$type\": \"number\", \"$value\": " + current + "}}");

        var result = document.UpdateFrom(new TokenDocumentBuilder().Token("Big", 9007199254740993L).Build());

        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Changed.ShouldBe(["Big"]);
        document.ToString().ShouldBe("{\"Big\": {\"$type\": \"number\", \"$value\": 9007199254740993}}");
    }

    [Fact]
    public void A_reference_is_overwritten_only_when_asked()
    {
        var document = TokenDocument.Load(File);

        var result = document.UpdateFrom(Source(120, 5), new TokenUpdateOptions { OverwriteReferences = true });

        result.Changed.ShouldBe(["Enemy.Range"]);
        document.ToString().ShouldContain("\"Range\": { \"$value\": 5 }", Case.Sensitive);
    }

    [Fact]
    public void Tokens_the_source_lacks_are_deleted_only_when_asked_and_never_when_referenced()
    {
        var kept = TokenDocument.Load(File);
        kept.UpdateFrom(Source(120, 100)).Removed.ShouldBeEmpty();
        kept.ToString().ShouldContain("Legacy", Case.Sensitive);

        var deleted = TokenDocument.Load(File);
        var result = deleted.UpdateFrom(Source(120, 100), new TokenUpdateOptions { DeleteMissing = true });
        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Removed.ShouldBe(["Enemy.Legacy"]);
        deleted.ToString().ShouldNotContain("Legacy", Case.Sensitive);

        // Base is referenced by Range, and the source lacks it: nothing is applied.
        var referenced = TokenDocument.Load(File);
        var refused = referenced.UpdateFrom(new TokenDocumentBuilder().Token("Enemy.Speed", 1).Token("Enemy.Range", 2).Build(), new TokenUpdateOptions { DeleteMissing = true });
        refused.Applied.ShouldBeFalse();
        refused.Error!.Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        referenced.ToString().ShouldBe(File.Replace("\r\n", "\n"));
        referenced.Version.ShouldBe(0);
    }

    // One refused edit leaves the whole document unchanged.
    [Fact]
    public void An_update_with_a_refused_edit_applies_nothing()
    {
        var document = TokenDocument.Load(File);
        var source = new TokenDocumentBuilder().Token("Enemy.Speed", 1).Token("Enemy.Base", new TokenDimension(2, TokenDimensionUnit.Px)).Build();

        var result = document.UpdateFrom(source);

        result.Applied.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        document.ToString().ShouldBe(File.Replace("\r\n", "\n"));
    }

    [Fact]
    public void An_update_that_changes_nothing_leaves_the_version()
    {
        var document = TokenDocument.Load(File);

        var result = document.UpdateFrom(new TokenDocumentBuilder().Token("Enemy.Speed", 120).Build());

        result.Applied.ShouldBeTrue();
        result.Changed.ShouldBeEmpty();
        document.Version.ShouldBe(0);
    }

    private const string Extended = """{"a": {"$type": "number", "x": {"$value": 1}}, "b": {"$extends": "{a}"}}""";

    // A token a group inherits through $extends (spec 6.4.2) is not missing: an equal source value writes nothing, so the
    // token keeps following its base (QA on the release candidate, finding 2).
    [Fact]
    public void An_inherited_token_with_the_same_value_is_left_inherited()
    {
        var document = TokenDocument.Load(Extended);

        var result = document.UpdateFrom(new TokenDocumentBuilder().Token("a.x", 1).Token("b.x", 1).Build());

        result.Applied.ShouldBeTrue(result.Error?.Message);
        (result.Changed.Count, result.Added.Count).ShouldBe((0, 0));
        document.Version.ShouldBe(0);
        document.ToString().ShouldBe(Extended);
    }

    // A document updated from a copy of itself changes nothing, inherited tokens included.
    [Fact]
    public void An_update_from_a_copy_with_inherited_tokens_changes_nothing()
    {
        var document = TokenDocument.Load(Extended);

        var result = document.UpdateFrom(TokenDocument.Load(Extended));

        result.Applied.ShouldBeTrue(result.Error?.Message);
        (result.Changed.Count, result.Added.Count).ShouldBe((0, 0));
        document.ToString().ShouldBe(Extended);
    }

    // An inherited token whose source value differs, from the start or once its base changed, gets a local override.
    [Fact]
    public void An_inherited_token_with_another_value_gets_an_override()
    {
        var differs = TokenDocument.Load(Extended);
        var result = differs.UpdateFrom(new TokenDocumentBuilder().Token("a.x", 1).Token("b.x", 2).Build());
        result.Added.ShouldBe(["b.x"]);
        Read(differs).ShouldBe((1, 2));

        var baseMoved = TokenDocument.Load(Extended);
        result = baseMoved.UpdateFrom(new TokenDocumentBuilder().Token("a.x", 2).Token("b.x", 1).Build());
        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Changed.ShouldBe(["a.x"]);
        result.Added.ShouldBe(["b.x"]);
        Read(baseMoved).ShouldBe((2, 1));
    }

    // The update reads with the document's own load options (finding 3): here a file past the default size limit.
    [Fact]
    public void The_update_reads_with_the_document_s_load_options()
    {
        var json = new System.Text.StringBuilder("{\"a\": {\"$type\": \"number\", \"$value\": 1}");
        var text = json.Append(' ', 16 * 1024 * 1024).Append('}').ToString();
        var document = TokenDocument.Load(text, new TokenLoadOptions { MaxFileSize = 32L * 1024 * 1024 });

        var result = document.UpdateFrom(new TokenDocumentBuilder().Token("a", 2).Build());

        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Changed.ShouldBe(["a"]);
    }

    // A source token with no value refuses the update with its own error, and throws nothing (finding 4).
    [Fact]
    public void A_source_token_that_does_not_resolve_refuses_the_update_with_its_error()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}}""");

        var result = document.UpdateFrom(TokenDocument.Load("""{"a": {"$type": "number", "$value": "{nowhere}"}}"""));

        result.Applied.ShouldBeFalse();
        (result.Error!.Kind, result.Error.Path).ShouldBe((TokenErrorKind.MissingAliasTarget, "a"));
        document.Version.ShouldBe(0);
    }

    // A $ref token the document lacks is added keeping its reference, as an alias is (Phase 05 keeps references), in the
    // {"$ref"} value form AddToken writes; before, its missing $value was written as null and the add refused.
    [Fact]
    public void A_missing_ref_token_is_added_with_its_reference()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}}""");

        var result = document.UpdateFrom(TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}, "r": {"$type": "number", "$ref": "#/a"}}"""));

        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Added.ShouldBe(["r"]);
        document.ToString().ShouldContain("\"$value\": {\"$ref\": \"#/a\"}", Case.Sensitive);
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        tokens.GetDouble("r").ShouldBe(1);
        document.SetValue("a", 2).Applied.ShouldBeTrue();
        tokens.GetDouble("r").ShouldBe(2);
    }

    // The source is read with its own load options, so a valid source larger than the target's MaxFileSize is read whole;
    // an unreadable copy never stands for an empty source, which DeleteMissing would turn into deleting every token (PR #50
    // review).
    [Fact]
    public void A_source_past_the_target_s_size_limit_is_read_with_its_own_options()
    {
        const string Target = """{"a": {"$type": "number", "$value": 1}, "b": {"$type": "number", "$value": 2}}""";
        var document = TokenDocument.Load(Target, new TokenLoadOptions { MaxFileSize = 200 });
        var sourceJson = Target.Substring(0, Target.Length - 1) + new string(' ', 320) + "}";
        sourceJson.Length.ShouldBeInRange(380, 420);
        var source = TokenDocument.Load(sourceJson, new TokenLoadOptions { MaxFileSize = 10000 });
        source.Errors.ShouldBeEmpty();

        var result = document.UpdateFrom(source, new TokenUpdateOptions { DeleteMissing = true });

        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Removed.ShouldBeEmpty();
        document.ToString().ShouldBe(Target);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_malformed_source_is_refused_and_the_target_is_unchanged(bool deleteMissing)
    {
        const string Target = """{"a": {"$type": "number", "$value": 1}, "b": {"$type": "number", "$value": 2}}""";
        var document = TokenDocument.Load(Target);

        var result = document.UpdateFrom(TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}"""), new TokenUpdateOptions { DeleteMissing = deleteMissing });

        result.Applied.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(TokenErrorKind.MalformedJson);
        result.Removed.ShouldBeEmpty();
        document.ToString().ShouldBe(Target);
        document.Version.ShouldBe(0);
    }

    // A new empty group is added and reported (finding 5).
    [Fact]
    public void A_new_empty_group_is_added_and_reported()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}}""");

        var result = document.UpdateFrom(new TokenDocumentBuilder().Token("a", 1).Group("g").Build());

        result.Applied.ShouldBeTrue(result.Error?.Message);
        result.Added.ShouldBe(["g"]);
        document.ToString().ShouldContain("\"g\"", Case.Sensitive);
    }

    private static (double A, double B) Read(TokenDocument document)
    {
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        return (tokens.GetDouble("a.x"), tokens.GetDouble("b.x"));
    }
}

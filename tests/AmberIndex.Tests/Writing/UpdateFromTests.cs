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
}

using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's errors and Strict article (docs/articles/errors-and-strict.md), run and checked.</summary>
public sealed class ErrorsSnippets
{
    private const string Commented = """
        {
          // Tuned for the first boss.
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 }, /* pixels per second */
          },
        }
        """;

    [Fact]
    public void Comments_and_trailing_commas_load_and_are_kept()
    {
        #region lenient
        var document = TokenDocument.Load(Commented);
        // document.Errors is empty, and the comments and trailing commas are saved back as written.
        #endregion

        document.Errors.ShouldBeEmpty();
        document.ToString().ShouldBe(Commented);
    }

    [Fact]
    public void Strict_reports_what_is_outside_the_spec()
    {
        #region strict
        var document = TokenDocument.Load(Commented, new TokenLoadOptions { Strict = true });
        // Each comment and trailing comma is now a StrictJsonViolation error; the file still loads and saves unchanged.
        #endregion

        document.Errors.Count.ShouldBe(4);
        document.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.StrictJsonViolation && e.Severity == TokenErrorSeverity.Error);
        document.ToString().ShouldBe(Commented);
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        tokens.GetSingle("Enemy.Speed").ShouldBe(120f);
    }

    [Fact]
    public void A_note_member_is_kept_with_a_warning()
    {
        #region note-member
        var document = TokenDocument.Load("""{ "Speed": { "$type": "number", "$value": 120, "comment": "tuned" } }""");
        TokenError warning = document.Errors.Single();
        // warning.Kind is InvalidMember and warning.Severity is Warning (an Error under Strict); its message suggests
        // $description for a note, or $extensions for tool data. The member is kept and saved as written.
        #endregion

        warning.Kind.ShouldBe(TokenErrorKind.InvalidMember);
        warning.Severity.ShouldBe(TokenErrorSeverity.Warning);
        warning.Message.ShouldContain("$description", Case.Sensitive);
        TokenDocument.Load("""{ "Speed": { "$type": "number", "$value": 120, "comment": "tuned" } }""", new TokenLoadOptions { Strict = true })
            .Errors.Single().Severity.ShouldBe(TokenErrorSeverity.Error);
    }

    [Fact]
    public void Resolution_problems_are_listed_by_the_set()
    {
        #region set-errors
        var document = TokenDocument.Load("""{ "Boss": { "Speed": { "$type": "number", "$value": "{Enemy.Speed}" } } }""");
        var tokens = new TokenSet();
        tokens.AddLayer(document);

        // document.Errors is empty: the file reads fine on its own, and another layer could supply Enemy.Speed.
        // tokens.Errors names the alias that leads nowhere once the layers are merged.
        foreach (TokenError error in tokens.Errors)
        {
            Log($"{error.Severity} {error.Kind} at {error.Path}, layer {error.LayerIndex}, line {error.Line}: {error.Message}");
        }
        #endregion

        document.Errors.ShouldBeEmpty();
        var found = tokens.Errors.ShouldHaveSingleItem();
        found.Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        found.Path.ShouldBe("Boss.Speed");
        found.LayerIndex.ShouldBe(0);
        found.Document.ShouldBeSameAs(document);
        Logged.ShouldHaveSingleItem().ShouldStartWith("Error MissingAliasTarget at Boss.Speed, layer 0, line 1: ", Case.Sensitive);
        tokens.TryGetSingle("Boss.Speed", out _).ShouldBeFalse();
    }

    [Fact]
    public void Types_and_units_outside_the_spec_are_warnings_and_stay_raw()
    {
        #region raw-warnings
        var document = TokenDocument.Load("""
            {
              "flags": { "godMode": { "$type": "boolean", "$value": false } },
              "size": { "gap": { "$type": "dimension", "$value": { "value": 4, "unit": "em" } } }
            }
            """);
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        // tokens.Errors: UnknownType at flags.godMode (boolean is not a DTCG type) and UnknownUnit at size.gap (em is not
        // a DTCG unit, though a later format version may add it), both warnings; Strict makes them errors. Both tokens
        // keep their raw JSON: the typed read (GetDimension) fails, and GetRaw reads them.
        string godMode = tokens.GetRaw("flags.godMode").GetRawText(); // false
        string gap = tokens.GetRaw("size.gap").GetRawText();          // { "value": 4, "unit": "em" }
        #endregion

        tokens.Errors.Select(e => (e.Kind, e.Path, e.Severity)).ShouldBe(
            [
                (TokenErrorKind.UnknownType, "flags.godMode", TokenErrorSeverity.Warning),
                (TokenErrorKind.UnknownUnit, "size.gap", TokenErrorSeverity.Warning),
            ],
            ignoreOrder: true);
        godMode.ShouldBe("false");
        gap.ShouldBe("""{ "value": 4, "unit": "em" }""");
        tokens.TryGetDimension("size.gap", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("{ \"a\" /* note */ : { \"$type\": \"number\", \"$value\": 1 } }")]
    [InlineData("{\n  // a note \u2028 with a line separator\n  \"a\": { \"$type\": \"number\", \"$value\": 1 }\n}")]
    [InlineData("{\n  // a note \u2029 with a paragraph separator\n  \"a\": { \"$type\": \"number\", \"$value\": 1 }\n}")]
    public void The_comments_the_reader_cannot_load_are_MalformedJson(string json)
    {
        TokenDocument.Load(json).Errors.ShouldHaveSingleItem().Kind.ShouldBe(TokenErrorKind.MalformedJson);
    }

    private List<string> Logged { get; } = [];

    private void Log(string line) => Logged.Add(line);

    [Fact]
    public void A_value_that_does_not_fit_its_official_type_is_an_error()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load("""{ "gap": { "$type": "dimension", "$value": { "value": 4 } } }"""));

        var error = tokens.Errors.ShouldHaveSingleItem();
        (error.Kind, error.Severity).ShouldBe((TokenErrorKind.TypeMismatch, TokenErrorSeverity.Error));
        tokens.TryGetDimension("gap", out _).ShouldBeFalse();
    }
}

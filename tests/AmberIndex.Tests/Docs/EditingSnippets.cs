using System.IO;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's editing and saving article (docs/articles/editing.md), run and checked.</summary>
public sealed class EditingSnippets
{
    private static readonly byte[] GameBytes = DocExamples.ReadBytes("game.tokens.json");

    [Fact]
    public void An_unedited_document_saves_byte_for_byte()
    {
        using Stream stream = new MemoryStream(GameBytes);
        using var saved = new MemoryStream();

        #region round-trip
        var document = TokenDocument.Load(stream);
        document.Save(saved); // exactly the bytes that were loaded: layout, comments, number text, line endings, BOM
        #endregion

        saved.ToArray().ShouldBe(GameBytes);
    }

    [Fact]
    public void Set_a_number()
    {
        var document = TokenDocument.Load(GameBytes);

        #region set-value
        TokenEditResult result = document.SetValue("Enemy.Speed", 140);
        // result.Applied is true. Only the text 120 became 140; every other byte of the file is unchanged.
        #endregion

        result.Applied.ShouldBeTrue();
        document.ToString().ShouldBe(Text().Replace("\"$value\": 120,", "\"$value\": 140,"));
    }

    [Fact]
    public void Set_an_alias_and_a_raw_value()
    {
        var document = TokenDocument.Load(GameBytes);

        #region alias-and-raw
        document.SetAlias("Enemy.Spread", "Enemy.Speed");   // writes "{Enemy.Speed}" as the $value
        document.SetRawValue("color.accent", """{ "colorSpace": "srgb", "components": [0, 0.5, 1] }""");
        document.SetDescription("Enemy.Spread", "Same as the walk speed for now");
        #endregion

        document.Version.ShouldBe(3);
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        tokens.Errors.ShouldBeEmpty();
        tokens.GetDouble("Enemy.Spread").ShouldBe(120);
        tokens.GetRaw("color.accent").GetRawText().ShouldBe("""{ "colorSpace": "srgb", "components": [0, 0.5, 1] }""");
        tokens.TryGetInfo("Enemy.Spread", out var info).ShouldBeTrue();
        info!.Description.ShouldBe("Same as the walk speed for now");
    }

    [Fact]
    public void Add_and_delete()
    {
        var document = TokenDocument.Load(GameBytes);

        #region add-delete
        document.AddToken("Enemy.Jump", type: null, valueJson: "300", description: "Jump height in pixels");
        document.AddGroup("Player");
        document.AddToken("Player.Speed", "number", "160", description: null);
        document.Delete("Enemy.Spread");
        #endregion

        var tokens = new TokenSet();
        tokens.AddLayer(document);
        tokens.Errors.ShouldBeEmpty();
        tokens.GetSingle("Enemy.Jump").ShouldBe(300f);
        tokens.GetSingle("Player.Speed").ShouldBe(160f);
        tokens.TryGetInfo("Enemy.Spread", out _).ShouldBeFalse();
    }

    [Fact]
    public void A_refused_edit_leaves_the_document_unchanged()
    {
        var document = TokenDocument.Load(GameBytes);

        #region refused
        TokenEditResult result = document.Delete("Enemy.Speed");
        if (!result.Applied)
        {
            // result.Error.Kind is MissingAliasTarget: Enemy.Boss.Speed aliases Enemy.Speed, so deleting it would leave a
            // dangling alias. The document is unchanged.
            TokenError why = result.Error!;
        }
        #endregion

        result.Applied.ShouldBeFalse();
        result.Error.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        document.Version.ShouldBe(0);
        document.ToUtf8Bytes().ShouldBe(GameBytes);
        document.SetAlias("Enemy.Spread", "Enemy.Nowhere").Error.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        document.SetValue("color.accent", 1).Error.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        document.ToUtf8Bytes().ShouldBe(GameBytes);
    }

    [Fact]
    public void Rename_and_move_rewrite_references_in_every_layer()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(GameBytes));
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("hard.tokens.json")));

        #region rename-move
        tokens.Rename("Enemy.Speed", "Pace");     // both layers rename it; {Enemy.Speed} becomes {Enemy.Pace}
        tokens.Move("Enemy.Boss", "");            // Enemy.Boss becomes Boss, at the end of the root group
        float bossSpeed = tokens.GetSingle("Boss.Speed"); // 180: still the alias, now {Enemy.Pace}
        #endregion

        bossSpeed.ShouldBe(180f);
        tokens.Errors.ShouldBeEmpty();
        tokens.Layers[0].ToString().ShouldContain("\"{Enemy.Pace}\"", Case.Sensitive);
        tokens.Layers[1].ToString().ShouldContain("\"Pace\"", Case.Sensitive);
    }

    [Fact]
    public void Create_a_new_document()
    {
        #region create
        var document = TokenDocument.Create(new TokenFormatting { Indent = "    ", NewLine = "\n" });
        document.AddToken("water.submersion", "number", "0.35", "Depth fraction at which a character counts as submerged");
        string json = document.ToString();
        #endregion

        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(json));
        tokens.Errors.ShouldBeEmpty();
        tokens.GetDouble("water.submersion").ShouldBe(0.35);
        json.ShouldContain("\n    \"water\": {", Case.Sensitive);
    }

    private static string Text() => System.Text.Encoding.UTF8.GetString(GameBytes);
}

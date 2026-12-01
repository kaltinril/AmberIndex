using System.Collections.Generic;
using System.IO;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>
/// The code of the docs site's getting-started article (docs/articles/getting-started.md): each region is shown there, and
/// each test runs it and checks what the article says it does.
/// </summary>
public sealed class GettingStartedSnippets
{
    [Fact]
    public void Load_a_file_into_a_token_set()
    {
        using Stream stream = DocExamples.OpenRead("game.tokens.json");

        #region load
        var document = TokenDocument.Load(stream);
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        #endregion

        tokens.Errors.ShouldBeEmpty();
        tokens.Layers.ShouldHaveSingleItem().ShouldBeSameAs(document);
    }

    [Fact]
    public void Read_values_by_path()
    {
        var tokens = Game();

        #region read
        float speed = tokens.GetSingle("Enemy.Speed");        // 120
        double spread = tokens.GetDouble("Enemy.Spread");     // 0.35
        int bossSpeed = tokens.GetInt32("Enemy.Boss.Speed");  // 120, through the alias {Enemy.Speed}
        #endregion

        speed.ShouldBe(120f);
        spread.ShouldBe(0.35);
        bossSpeed.ShouldBe(120);
    }

    [Fact]
    public void Try_to_read_a_value()
    {
        var tokens = Game();

        #region try-read
        if (!tokens.TryGetSingle("Enemy.Jump", out float jump))
        {
            jump = 300; // no token has the path; GetSingle would throw KeyNotFoundException
        }
        #endregion

        jump.ShouldBe(300f);
        Should.Throw<KeyNotFoundException>(() => tokens.GetSingle("Enemy.Jump"));
    }

    [Fact]
    public void Read_a_type_kept_as_raw_JSON()
    {
        var tokens = Game();

        #region raw
        RawTokenValue accent = tokens.GetRaw("color.accent");
        string json = accent.GetRawText(); // { "colorSpace": "srgb", "components": [1, 0.5, 0] }
        string? type = accent.Type;        // "color"
        #endregion

        json.ShouldBe("""{ "colorSpace": "srgb", "components": [1, 0.5, 0] }""");
        type.ShouldBe("color");
    }

    [Fact]
    public void List_the_tokens_and_groups()
    {
        var tokens = Game();
        var lines = new List<string>();

        #region list
        foreach (TokenInfo info in tokens.GetTokens())
        {
            lines.Add(info.IsGroup ? info.Path + "/" : $"{info.Path}: {info.Type}");
        }
        #endregion

        lines.ShouldBe(["Enemy/", "Enemy.Speed: number", "Enemy.Spread: number", "Enemy.Boss/", "Enemy.Boss.Speed: number", "color/", "color.accent: color"]);
    }

    [Fact]
    public void Nothing_throws_for_bad_content()
    {
        #region bad-content
        var broken = TokenDocument.Load("{ \"Enemy\": { \"Speed\": ");
        // No exception: broken.Errors holds one MalformedJson error, with its line and column.
        #endregion

        broken.Errors.ShouldHaveSingleItem().Kind.ShouldBe(TokenErrorKind.MalformedJson);
    }

    internal static TokenSet Game()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("game.tokens.json")));
        return tokens;
    }
}

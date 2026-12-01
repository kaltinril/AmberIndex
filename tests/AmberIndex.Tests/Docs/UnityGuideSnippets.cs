using System.Collections.Generic;
using System.IO;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>
/// The AmberIndex calls of the docs site's Unity guide (docs/articles/unity.md), run against its example file. The guide's
/// MonoBehaviour code needs UnityEngine, so it is shown as written there; every AmberIndex call in it is checked here.
/// </summary>
public sealed class UnityGuideSnippets
{
    private static readonly string BaseText = Encoding.UTF8.GetString(DocExamples.ReadBytes("Base.tokens.json"));

    [Fact]
    public void Awake_loads_reads_and_lists_no_problems()
    {
        var warnings = new List<string>();

        // EnemyTuning.Awake, with baseTokens.text and Debug.LogWarning replaced.
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(BaseText));
        foreach (TokenError error in tokens.Errors)
        {
            warnings.Add(error.ToString());
        }

        float jumpHeight = tokens.GetSingle("Enemy.JumpHeight");
        float speed = tokens.GetSingle("Enemy.Speed");

        warnings.ShouldBeEmpty();
        jumpHeight.ShouldBe(2f);
        speed.ShouldBe(3.5f);
    }

    [Fact]
    public void The_raw_bytes_load_the_same()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(new MemoryStream(Encoding.UTF8.GetBytes(BaseText))));

        tokens.GetSingle("Enemy.Speed").ShouldBe(3.5f);
    }

    [Fact]
    public void A_problem_is_listed_with_a_readable_line()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load("{ \"Enemy\": { \"Speed\": { \"$value\": 3.5 } } }"));

        var error = tokens.Errors.ShouldHaveSingleItem();
        error.Kind.ShouldBe(TokenErrorKind.MissingType);
        error.ToString().ShouldContain("Enemy.Speed", Case.Sensitive);
        tokens.TryGetSingle("Enemy.Speed", out _).ShouldBeFalse();
    }

    [Fact]
    public void Reloading_builds_a_new_set_from_the_new_text()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(BaseText));
        string downloaded = BaseText.Replace("3.5", "5");

        // TokenReloader.Apply
        var next = new TokenSet();
        next.AddLayer(TokenDocument.Load(downloaded));
        if (next.Errors.Count == 0)
        {
            tokens = next;
        }

        tokens.GetSingle("Enemy.Speed").ShouldBe(5f);
    }
}

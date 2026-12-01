using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's note on moving from the AnimationEditor parser (docs/articles/animation-editor.md), run and checked.</summary>
public sealed class AnimationEditorNoteSnippets
{
    [Fact]
    public void A_picker_lists_the_number_tokens_and_their_problems()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("game.tokens.json")));
        tokens.AddLayer(TokenDocument.Load("""{ "Enemy": { "Lost": { "$type": "number", "$value": "{Enemy.Gone}" } } }"""));
        var picker = new List<string>();

        #region picker
        // Every number token, in document order, for a picker; a token in error is marked.
        foreach (TokenInfo info in tokens.GetTokens("number"))
        {
            picker.Add(info.IsInError ? info.Path + " (error)" : info.Path);
        }

        // The problems at one token, for a tooltip or an errors panel.
        var problems = tokens.Errors.Where(error => error.Path == "Enemy.Lost").Select(error => error.Message);
        #endregion

        picker.ShouldBe(["Enemy.Speed", "Enemy.Spread", "Enemy.Boss.Speed", "Enemy.Lost (error)"]);
        problems.ShouldHaveSingleItem().ShouldContain("Enemy.Gone", Case.Sensitive);
    }
}

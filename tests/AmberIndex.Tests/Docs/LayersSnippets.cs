using System;
using System.IO;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's layers article (docs/articles/layers.md), run and checked.</summary>
public sealed class LayersSnippets
{
    [Fact]
    public void A_later_layer_overrides_by_path_and_aliases_resolve_after_the_merge()
    {
        using Stream baseFile = DocExamples.OpenRead("game.tokens.json");
        using Stream hardFile = DocExamples.OpenRead("hard.tokens.json");

        #region layers
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(baseFile)); // layer 0: the base values
        tokens.AddLayer(TokenDocument.Load(hardFile)); // layer 1: overrides for hard mode

        float speed = tokens.GetSingle("Enemy.Speed");          // 180: layer 1 wins
        float bossSpeed = tokens.GetSingle("Enemy.Boss.Speed"); // 180: {Enemy.Speed} resolves after the merge
        float spread = tokens.GetSingle("Enemy.Spread");        // 0.35: only layer 0 writes it
        float armor = tokens.GetSingle("Enemy.Armor");          // 5: a path only layer 1 adds
        #endregion

        speed.ShouldBe(180f);
        bossSpeed.ShouldBe(180f);
        spread.ShouldBe(0.35f);
        armor.ShouldBe(5f);
        tokens.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Which_layer_defines_a_token()
    {
        var tokens = HardMode();

        #region which-layer
        tokens.TryGetInfo("Enemy.Speed", out TokenInfo? info);
        int layer = info!.LayerIndex; // 1: the hard-mode file writes it last
        #endregion

        layer.ShouldBe(1);
        tokens.TryGetInfo("Enemy.Spread", out var spread).ShouldBeTrue();
        spread!.LayerIndex.ShouldBe(0);
    }

    [Fact]
    public void A_document_belongs_to_one_set()
    {
        var tokens = HardMode();
        var document = tokens.Layers[0];

        #region one-set
        var other = new TokenSet();
        // other.AddLayer(document) would throw InvalidOperationException: a document belongs to one set at a time.
        other.AddLayer(TokenDocument.Load(document.ToUtf8Bytes())); // a copy may join another set
        #endregion

        Should.Throw<InvalidOperationException>(() => new TokenSet().AddLayer(document));
        other.GetSingle("Enemy.Speed").ShouldBe(120f);
    }

    [Fact]
    public void An_edit_after_AddLayer_is_read_through_a_new_set()
    {
        var tokens = HardMode();
        var hard = tokens.Layers[1];

        #region edit-then-read
        hard.SetValue("Enemy.Speed", 200);
        float stillOld = tokens.GetSingle("Enemy.Speed"); // 180: the set keeps the version it resolved

        var updated = new TokenSet();
        updated.AddLayer(TokenDocument.Load(tokens.Layers[0].ToUtf8Bytes()));
        updated.AddLayer(TokenDocument.Load(hard.ToUtf8Bytes()));
        float edited = updated.GetSingle("Enemy.Speed"); // 200
        #endregion

        stillOld.ShouldBe(180f);
        edited.ShouldBe(200f);
    }

    private static TokenSet HardMode()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("game.tokens.json")));
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("hard.tokens.json")));
        return tokens;
    }
}

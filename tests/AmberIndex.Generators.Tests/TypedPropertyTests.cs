using System;
using System.Collections.Generic;
using System.IO;
using AmberIndex.Generators.Tests.Generated;
using Shouldly;
using Xunit;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// F09.2: the accessors this project's own build generated from <c>Fixtures/game.tokens.json</c> and
/// <c>Fixtures/ui.tokens.json</c> (the generator is its analyzer) are handles bound to the set given to <c>Initialize</c>:
/// typed by the core's rules, created on first read, updated by reloads. The tests share static classes, so they run one
/// at a time.
/// </summary>
[Collection(nameof(TypedPropertyTests))]
public sealed class TypedPropertyTests
{
    private static readonly string Json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "game.tokens.json"));

    private static readonly string Ui = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ui.tokens.json"));

    [Fact]
    public void Number_tokens_are_float_handles_typed_by_the_core_s_rules()
    {
        var tokens = Set(Json);
        GameTokens.Initialize(tokens);

        TokenHandle<float> speed = GameTokens.Enemy.Speed;
        speed.Value.ShouldBe(120f);
        GameTokens.Enemy.Boss.Eye.Value.ShouldBe(120f);
        GameTokens.Elite.Armor.Value.ShouldBe(3f);
        GameTokens.Elite.Speed.Value.ShouldBe(120f);
        GameTokens.brand.accent.Root.Value.ShouldBe(7f);
        GameTokens.Enemy.Speed.ShouldBeSameAs(tokens.Single("Enemy.Speed"));
    }

    // Every official type the core resolves (Phase 10) is the core's own typed handle for the token.
    [Fact]
    public void Official_types_the_core_resolves_are_typed_handles()
    {
        var game = Set(Json);
        GameTokens.Initialize(game);
        var ui = Set(Ui);
        UiTokens.Initialize(ui);

        ((object)GameTokens.brand.primary).ShouldBeSameAs(game.Color("brand.primary"));
        var pairs = new (object Generated, object Core)[]
        {
            (UiTokens.size, ui.Dimension("size")),
            (UiTokens.fade, ui.Duration("fade")),
            (UiTokens.ink, ui.Color("ink")),
            (UiTokens.heavy, ui.FontWeight("heavy")),
            (UiTokens.body, ui.FontFamily("body")),
            (UiTokens.ease, ui.CubicBezier("ease")),
            (UiTokens.dashed, ui.StrokeStyle("dashed")),
            (UiTokens.frame, ui.Border("frame")),
            (UiTokens.slide, ui.Transition("slide")),
            (UiTokens.lift, ui.Shadow("lift")),
            (UiTokens.sky, ui.Gradient("sky")),
            (UiTokens.heading, ui.Typography("heading")),
        };
        foreach (var (generated, core) in pairs)
        {
            generated.ShouldBeSameAs(core);
        }
    }

    // A value the core keeps raw (a dimension in em), non-standard and vendor types are raw handles.
    [Fact]
    public void Other_values_are_raw_handles()
    {
        GameTokens.Initialize(Set(Json));
        UiTokens.Initialize(Set(Ui));

        RawTokenHandle wide = UiTokens.wide;
        wide.Value.Type.ShouldBe("dimension");
        GameTokens.flags.godMode.Value.GetRawText().ShouldBe("false");
        GameTokens.vendor.thing.Value.GetRawText().ShouldBe("{ \"a\": 1 }");
    }

    [Fact]
    public void Values_update_on_reload()
    {
        var tokens = Set(Json);
        GameTokens.Initialize(tokens);
        var changes = new List<(float, float)>();
        GameTokens.Enemy.Speed.Changed += (old, now) => changes.Add((old, now));

        tokens.Reload(0, Json.Replace("\"$value\": 120", "\"$value\": 140", StringComparison.Ordinal));

        GameTokens.Enemy.Speed.Value.ShouldBe(140f);
        GameTokens.Elite.Speed.Value.ShouldBe(140f);
        changes.ShouldBe([(120f, 140f)]);
    }

    // Handles are created on first read, so Initialize costs nothing per token and a missing token fails only when read.
    [Fact]
    public void Handles_are_created_on_first_read()
    {
        var partial = Set("""{"Enemy": {"$type": "number", "Speed": {"$value": 5}}}""");

        GameTokens.Initialize(partial);

        GameTokens.Enemy.Speed.Value.ShouldBe(5f);
        Should.Throw<KeyNotFoundException>(() => GameTokens.Elite.Armor);
    }

    // A second Initialize binds every accessor to the new set; reading before any Initialize says what to do.
    [Fact]
    public void Initialize_binds_and_rebinds()
    {
        GameTokens.Initialize(Set(Json));
        GameTokens.Enemy.Speed.Value.ShouldBe(120f);

        GameTokens.Initialize(Set(Json.Replace("\"$value\": 120", "\"$value\": 90", StringComparison.Ordinal)));

        GameTokens.Enemy.Speed.Value.ShouldBe(90f);
        Should.Throw<ArgumentNullException>(() => GameTokens.Initialize(null!));
    }

    private static TokenSet Set(string json)
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(json));
        return tokens;
    }
}

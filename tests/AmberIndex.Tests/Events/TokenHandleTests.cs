using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.1 typed handles (design: Requirement 3, core types <c>TokenHandle&lt;T&gt;</c>; public API draft 1.4 and the handle
/// table in section 2): a cached reference to one path, created once per path and type, that reads the set's current
/// state with no lock and keeps its last good value while the token is in error. Creating one for a path that does not
/// exist throws, so a typo fails at startup.
/// </summary>
public sealed class TokenHandleTests
{
    private const string Json = """
        {"Enemy": {"$type": "number", "Speed": {"$value": 120}, "Spread": {"$value": 1.5}, "Huge": {"$value": 1e39},
          "Bad": {"$value": "x"}},
         "color": {"$type": "color", "accent": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}}
        """;

    [Fact]
    public void A_handle_reads_the_resolved_value()
    {
        var tokens = Set(Json);

        var speed = tokens.Single("Enemy.Speed");

        speed.Path.ShouldBe("Enemy.Speed");
        speed.Value.ShouldBe(120f);
        tokens.Double("Enemy.Spread").Value.ShouldBe(1.5);
        tokens.Int32("Enemy.Speed").Value.ShouldBe(120);
        tokens.Raw("color.accent").Value.GetRawText().ShouldBe("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}");
        tokens.Raw("color.accent").Value.Type.ShouldBe("color");
        var state = speed.State;
        (state.Value, state.IsInError, state.Error).ShouldBe((120f, false, (TokenError?)null));
    }

    // Design: creating a handle for a path that does not exist throws; the API draft's table gives the other cases.
    [Fact]
    public void Creating_a_handle_fails_like_the_matching_Get()
    {
        var tokens = Set(Json);

        Should.Throw<KeyNotFoundException>(() => tokens.Single("Enemy.Sped"));
        Should.Throw<KeyNotFoundException>(() => tokens.Double("Enemy"));
        Should.Throw<InvalidOperationException>(() => tokens.Single("color.accent")).Message.ShouldContain("color", Case.Sensitive);
        Should.Throw<FormatException>(() => tokens.Int32("Enemy.Spread"));
        Should.Throw<FormatException>(() => tokens.Single("Enemy.Huge"));
        Should.Throw<InvalidOperationException>(() => tokens.Double("Enemy.Bad")).Message.ShouldContain("TypeMismatch", Case.Sensitive);
        Should.Throw<InvalidOperationException>(() => tokens.Raw("Enemy.Bad"));
        Should.Throw<ArgumentNullException>(() => tokens.Single((string)null!));
    }

    // API draft 1.4: one shared handle per path and type.
    [Fact]
    public void A_path_and_type_have_one_handle()
    {
        var tokens = Set(Json);
        TokenPath.TryParse("Enemy.Speed", out var path).ShouldBeTrue();

        tokens.Single("Enemy.Speed").ShouldBeSameAs(tokens.Single("Enemy.Speed"));
        tokens.Single(path).ShouldBeSameAs(tokens.Single("Enemy.Speed"));
        tokens.Double(path).ShouldBeSameAs(tokens.Double("Enemy.Speed"));
        tokens.Int32(path).ShouldBeSameAs(tokens.Int32("Enemy.Speed"));
        tokens.Raw(path).ShouldBeSameAs(tokens.Raw("Enemy.Speed"));
        tokens.Raw("Enemy.Speed").Value.GetRawText().ShouldBe("120");
    }

    // A handle reads whatever state the set holds now: a layer added later updates it in place.
    [Fact]
    public void A_handle_follows_a_layer_added_after_it()
    {
        var tokens = Set(Json);
        var speed = tokens.Single("Enemy.Speed");
        var accent = tokens.Raw("color.accent");

        tokens.AddLayer(TokenDocument.Load("""{"Enemy": {"Speed": {"$value": 140}}}"""));

        speed.Value.ShouldBe(140f);
        accent.Value.GetRawText().ShouldBe("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}");
    }

    // The accessor table: a token in error that had a good value gets a handle, reading that value, in error.
    [Fact]
    public void A_handle_to_a_token_in_error_with_a_last_good_value_is_in_error()
    {
        var tokens = Set(Json);
        tokens.AddLayer(TokenDocument.Load("""{"Enemy": {"Speed": {"$value": "fast"}}}"""));

        var speed = tokens.Single("Enemy.Speed");

        var state = speed.State;
        state.Value.ShouldBe(120f);
        state.IsInError.ShouldBeTrue();
        state.Error.ShouldBeSameAs(tokens.Errors.Single(e => e.Path == "Enemy.Speed"));
        state.Error!.Kind.ShouldBe(TokenErrorKind.TypeMismatch);
    }

    // T07.1.2: the per-frame read allocates nothing (Phase 14, T14.2.1).
    [Fact]
    public void Reading_a_handle_allocates_nothing()
    {
#if NET
        var tokens = Set(Json);
        var speed = tokens.Single("Enemy.Speed");
        var raw = tokens.Raw("color.accent");
        var sum = 0f;

        Support.Allocation.Least(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                sum += speed.Value + speed.State.Value + raw.Value.Utf8.Length;
            }
        }).ShouldBe(0);
        sum.ShouldBeGreaterThan(0);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    private static TokenSet Set(string json)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(json));
        return set;
    }
}

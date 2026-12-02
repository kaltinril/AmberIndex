using System;
using System.Linq;
using AmberIndex.Mapping;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Mapping;

/// <summary>
/// Phase 06: the core half of the generated token-to-object mappers, used here as generated code uses it. A
/// <see cref="TokenScope"/> reads one state of a set by name; <see cref="TokenMappingCollector"/> matches names, converts
/// without truncating and reports, and <see cref="TokenMappingResult"/> lists what was read, by member ordinal, and the
/// tokens no member reads, in listing order.
/// </summary>
public sealed class TokenMappingCollectorTests
{
    private const string Tokens = """
        {
          "Boss": {
            "Speed": {"$type": "number", "$value": 140},
            "Broken": {"$type": "number", "$value": "{Missing}"},
            "Size": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}},
            "WindUp": {"$type": "duration", "$value": {"value": 1.25, "unit": "ms"}},
            "Eye": {"Spread": {"$type": "number", "$value": 2}},
            "Eyes": {"Spread": {"$type": "number", "$value": 3}},
            "speed": {"$type": "number", "$value": 1},
            "SPEED": {"$type": "number", "$value": 2}
          }
        }
        """;

    [Fact]
    public void A_scope_reads_one_group_by_name()
    {
        var boss = Set(Tokens).Scope("Boss");

        boss.Exists.ShouldBeTrue();
        boss.Path.ShouldBe("Boss");
        boss.TryGetDouble("Speed", out var speed).ShouldBeTrue();
        speed.ShouldBe(140);
        boss.TryGet<TokenDimension>("Size", out var size).ShouldBeTrue();
        size.ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
        boss.TryGet<TokenColor>("Size", out _).ShouldBeFalse();
        boss.TryGetToken("Broken", out var type, out _, out var error).ShouldBeTrue();
        type.ShouldBe("number");
        error.ShouldNotBeNull().Path.ShouldBe("Boss.Broken");
        boss.HasGroup("Eye").ShouldBeTrue();
        boss.Group("Eye").Path.ShouldBe("Boss.Eye");
        boss.Group("Speed").Exists.ShouldBeFalse();
        boss.MatchIgnoringCase("SpEeD", out var match).ShouldBe(3);
        match.ShouldBe("Speed");
        boss.GetNames().ShouldBe(["Speed", "Broken", "Size", "WindUp", "Eye", "Eyes", "speed", "SPEED"]);
        default(TokenScope).Exists.ShouldBeFalse();
        default(TokenScope).GetNames().ShouldBeEmpty();
    }

    // One value, many systems: a float member of a mapper reads the float TokenSet.GetSingle reads, rounded once from the
    // written text (rounding the double again gives 1f here), and a number past float's range is refused alike.
    [Fact]
    public void A_scope_and_the_collector_read_the_float_GetSingle_reads()
    {
        var set = Set("""{"Boss": {"$type": "number", "Spread": {"$value": 1.00000005960464477550}, "Huge": {"$value": 1e39}}}""");
        var boss = set.Scope("Boss");
        var c = new TokenMappingCollector(null);

        boss.TryGetSingle("Spread", out var scoped).ShouldBeTrue();
        c.ReadSingle(boss, "Spread", 0, "Boss.Spread", out var collected).ShouldBeTrue();

        set.GetSingle("Boss.Spread").ShouldBe(1.0000001f);
        scoped.ShouldBe(set.GetSingle("Boss.Spread"));
        collected.ShouldBe(set.GetSingle("Boss.Spread"));
        set.TryGetSingle("Boss.Huge", out _).ShouldBeFalse();
        boss.TryGetSingle("Huge", out _).ShouldBeFalse();
        c.ReadSingle(boss, "Huge", 1, "Boss.Huge", out _).ShouldBeFalse();
        boss.TryGetSingle("Missing", out _).ShouldBeFalse();
    }

    // 3.4028235e38 (how .NET prints float.MaxValue) is a double just above float.MaxValue that rounds to it as a float:
    // only a text that rounds to an infinite float is out of range.
    [Fact]
    public void The_collector_reads_a_number_just_above_float_MaxValue_as_GetSingle_does()
    {
        var set = Set("""{"Boss": {"$type": "number", "Spread": {"$value": 3.4028235e38}, "Huge": {"$value": 1e39}}}""");
        var c = new TokenMappingCollector(null);

        c.ReadSingle(set.Scope("Boss"), "Spread", 0, "Boss.Spread", out var f).ShouldBeTrue();
        c.ReadSingle(set.Scope("Boss"), "Huge", 1, "Boss.Huge", out _).ShouldBeFalse();

        f.ShouldBe(set.GetSingle("Boss.Spread"));
        f.ShouldBe(float.MaxValue);
        var error = c.ToResult(Shape(2), set.Scope("Boss")).Errors.ShouldHaveSingleItem();
        error.Kind.ShouldBe(TokenMappingErrorKind.ConversionFailed);
        error.Path.ShouldBe("Boss.Huge");
        error.Message.ShouldContain("out of the range of a 'float'", Case.Sensitive);
    }

    [Fact]
    public void Find_prefers_the_exact_name_then_the_alternative_then_one_name_ignoring_case()
    {
        var boss = Set(Tokens).Scope("Boss");
        var c = new TokenMappingCollector(null);

        c.Find(boss, "Speed", "speed", ignoreCase: true, required: false, 0, "Boss.Speed", out var exact).ShouldBeTrue();
        exact.ShouldBe("Speed");
        c.Find(boss, "Size2", "Size", ignoreCase: false, required: false, 1, "Boss.Size2", out var alternative).ShouldBeTrue();
        alternative.ShouldBe("Size");
        c.Find(boss, "WINDUP", null, ignoreCase: true, required: false, 2, "Boss.WindUp", out var folded).ShouldBeTrue();
        folded.ShouldBe("WindUp");
        c.Find(boss, "sPEED", null, ignoreCase: true, required: false, 3, "Boss.Ambiguous", out _).ShouldBeFalse();
        c.Find(boss, "Armor", null, ignoreCase: false, required: true, 4, "Boss.Armor", out _).ShouldBeFalse();
        c.Find(boss, "Health", null, ignoreCase: false, required: false, 5, "Boss.Health", out _).ShouldBeFalse();

        var result = c.ToResult(Shape(6), boss);
        result.Errors.Select(e => (e.Kind, e.Path, e.Member)).ShouldBe([
            (TokenMappingErrorKind.Ambiguous, "Boss.sPEED", "Boss.Ambiguous"),
            (TokenMappingErrorKind.MissingRequired, "Boss.Armor", "Boss.Armor"),
        ]);
        result.UnmatchedMembers.ShouldBe(["Boss.Health"]);
        result.AppliedMembers.ShouldBe(["M0", "M1", "M2"]);
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public void Reads_report_a_token_in_error_a_mismatch_and_a_group_and_keep_the_member()
    {
        var boss = Set(Tokens).Scope("Boss");
        var c = new TokenMappingCollector(null);

        c.ReadNumber(boss, "Broken", 0, "M.Broken", out _).ShouldBeFalse();
        c.ReadNumber(boss, "Size", 1, "M.Size", out _).ShouldBeFalse();
        c.Read<TokenDimension>(boss, "Eye", 2, "M.Eye", out _).ShouldBeFalse();
        c.Group(boss, "Speed", 3, "M.Speed", out _).ShouldBeFalse();

        var errors = c.ToResult(Shape(4), boss).Errors;
        errors.Select(e => (e.Kind, e.Path)).ShouldBe([
            (TokenMappingErrorKind.TokenInError, "Boss.Broken"),
            (TokenMappingErrorKind.ConversionFailed, "Boss.Size"),
            (TokenMappingErrorKind.ConversionFailed, "Boss.Eye"),
            (TokenMappingErrorKind.ConversionFailed, "Boss.Speed"),
        ]);
        errors[1].Message.ShouldContain("'dimension'", Case.Sensitive);
        errors[1].Message.ShouldContain("'number'", Case.Sensitive);
    }

    // Ticks, not TimeSpan.FromMilliseconds: on the net48 host that would round 1.25 ms to 1 ms.
    [Fact]
    public void A_duration_reads_as_a_time_span_to_the_tick_on_every_target()
    {
        var c = new TokenMappingCollector(null);

        c.ReadTimeSpan(Set(Tokens).Scope("Boss"), "WindUp", 0, "M.WindUp", out var windUp).ShouldBeTrue();

        windUp.Ticks.ShouldBe(12500);
    }

    [Theory]
    [InlineData(1.5, -2147483648d, 2147483648d, false)]
    [InlineData(2147483648d, -2147483648d, 2147483648d, false)]
    [InlineData(-2147483648d, -2147483648d, 2147483648d, true)]
    [InlineData(9223372036854775808d, -9223372036854775808d, 9223372036854775808d, false)]
    [InlineData(-9223372036854775808d, -9223372036854775808d, 9223372036854775808d, true)]
    [InlineData(double.NaN, 0d, 256d, false)]
    public void Whole_accepts_only_whole_numbers_in_range(double value, double min, double max, bool fits)
    {
        var c = new TokenMappingCollector(null);

        c.Whole(default, "N", 0, "M.N", value, min, max, "int").ShouldBe(fits);
    }

    [Fact]
    public void Applied_members_skip_the_members_of_a_group_that_was_not_read()
    {
        var eye = new TokenMappingShape(["Eye.Spread", "Eye.Blink"], ["Spread", "Blink"], [null, null], [null, null], false);
        var boss = new TokenMappingShape(["Boss.Speed", "Boss.Eye", "Boss.Health"], ["Speed", "Eye", "Health"], [null, null, null], [null, eye, null], false);
        var c = new TokenMappingCollector(null);

        c.Unmatched(1, "Boss.Eye");
        c.Unmatched(4, "Boss.Health");

        c.ToResult(boss, default).AppliedMembers.ShouldBe(["Boss.Speed"]);
        new TokenMappingCollector(null).ToResult(boss, default).AppliedMembers.ShouldBe(["Boss.Speed", "Boss.Eye", "Eye.Spread", "Eye.Blink", "Boss.Health"]);
    }

    [Fact]
    public void Unmatched_tokens_come_in_listing_order_with_groups_in_place()
    {
        var set = Set("""{"x": {"$type": "number", "$value": 1}, "A": {"a1": {"$type": "number", "$value": 1}, "a2": {"$type": "number", "$value": 1}}, "Read": {"$type": "number", "$value": 1}, "y": {"$type": "number", "$value": 1}}""");
        var shape = new TokenMappingShape(["M.Read"], ["Read"], [null], [null], false);

        new TokenMappingCollector(null).ToResult(shape, set.Scope(string.Empty)).UnmatchedTokens.ShouldBe(["x", "A.a1", "A.a2", "y"]);
    }

    [Fact]
    public void Unmatched_tokens_follow_the_names_members_actually_read()
    {
        var boss = Set(Tokens).Scope("Boss");
        var eye = new TokenMappingShape(["Eye.Spread"], ["Spread"], [null], [null], false);
        var shape = new TokenMappingShape(["B.Speed", "B.WindUp", "B.Eye"], ["Speed", "Windup", "Eyes"], [null, "WindUp", null], [null, null, eye], ignoreCase: false);

        new TokenMappingCollector(null).ToResult(shape, boss).UnmatchedTokens.ShouldBe(["Boss.Broken", "Boss.Size", "Boss.Eye.Spread", "Boss.speed", "Boss.SPEED"]);
    }

    // A live binding reads a member only when a change is at its path or below it.
    [Fact]
    public void A_collector_for_a_change_reads_only_the_members_it_touched()
    {
        var set = Set(Tokens);
        TokenSetChangedEventArgs? change = null;
        set.Changed += e => change = e;
        set.Reload(0, Tokens.Replace("\"Spread\": {\"$type\": \"number\", \"$value\": 2}", "\"Spread\": {\"$type\": \"number\", \"$value\": 5}"));
        var boss = set.Scope("Boss");
        var c = new TokenMappingCollector(change.ShouldNotBeNull());

        c.Find(boss, "Eye", null, false, false, 0, "B.Eye", out _).ShouldBeTrue();
        c.Find(boss, "Eyes", null, false, false, 1, "B.Eyes", out _).ShouldBeFalse();
        c.Find(boss, "Speed", null, false, false, 2, "B.Speed", out _).ShouldBeFalse();

        var result = c.ToResult(Shape(3), boss);
        result.AppliedMembers.ShouldBe(["M0"]);
        result.UnmatchedMembers.ShouldBeEmpty();
    }

    private static TokenMappingShape Shape(int members)
    {
        var names = Enumerable.Range(0, members).Select(i => "M" + i).ToArray();
        return new TokenMappingShape(names, new string?[members], new string?[members], new TokenMappingShape?[members], false);
    }

    private static TokenSet Set(string json)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(json));
        return set;
    }
}

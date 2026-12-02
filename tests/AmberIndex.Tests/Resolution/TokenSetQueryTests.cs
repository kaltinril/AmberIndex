using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;
using static AmberIndex.Tests.Resolution.TokenSetLayerTests;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// Dot-path queries (T02.8.1, T02.8.3) with the semantics of the public API draft, section 2 (T01.3.2): <c>Get*</c>
/// throws like <c>JsonElement</c> (a missing or group path <see cref="KeyNotFoundException"/>, the wrong type
/// <see cref="InvalidOperationException"/>, an unrepresentable number <see cref="FormatException"/>), <c>TryGet*</c>
/// returns false instead, and nothing truncates.
/// </summary>
public sealed class TokenSetQueryTests
{
    private const string Json = """
        {"Enemy": {"$type": "number", "Speed": {"$value": 120}, "Spread": {"$value": 1.5}, "Big": {"$value": 1e12},
         "Zero": {"$value": -0}, "Hundred": {"$value": 1e2}, "Huge": {"$value": 1e39}, "Fine": {"$value": 0.1},
         "Bad": {"$value": "x"}, "Alias": {"$value": "{Enemy.Speed}"}},
         "color": {"$type": "color", "accent": {"$root": {"$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}},
         "flag": {"$type": "boolean", "$value": true}}
        """;

    private static readonly TokenSet Tokens = Set(Json);

    [Fact]
    public void GetSingle_GetDouble_and_GetInt32_read_numbers()
    {
        Tokens.GetSingle("Enemy.Speed").ShouldBe(120f);
        Tokens.GetDouble("Enemy.Spread").ShouldBe(1.5);
        Tokens.GetInt32("Enemy.Speed").ShouldBe(120);
        Tokens.GetInt32("Enemy.Hundred").ShouldBe(100);
        Tokens.GetInt32("Enemy.Zero").ShouldBe(0);
        Tokens.GetDouble("Enemy.Alias").ShouldBe(120);
        BitConverter.DoubleToInt64Bits(Tokens.GetDouble("Enemy.Zero")).ShouldBe(BitConverter.DoubleToInt64Bits(-0d));
        Tokens.GetSingle("Enemy.Fine").ShouldBe(0.1f);
    }

    // A float is rounded once, from the written number: 1.00000005960464477550 sits just above the midpoint between 1 and
    // the next float, so it reads as the next float. Its nearest double sits exactly on that midpoint, so rounding the
    // double to a float would give 1, the wrong neighbour.
    [Fact]
    public void GetSingle_rounds_the_written_number_once_not_through_its_double()
    {
        var document = TokenDocument.Load("""{"$type": "number", "n": {"$value": 1.00000005960464477550}, "m": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(document);
        var n = tokens.Single("n");
        var m = tokens.Single("m");

        tokens.GetSingle("n").ShouldBe(1.0000001f);
        tokens.TryGetSingle("n", out var single).ShouldBeTrue();
        single.ShouldBe(1.0000001f);
        n.Value.ShouldBe(1.0000001f);

        // The shortest text of the double on the midpoint is just above it too; the set patches this edit in place.
        document.SetValue("m", 1.0000000596046448).Applied.ShouldBeTrue();

        tokens.GetRaw("m").GetRawText().ShouldBe("1.0000000596046448");
        tokens.PatchedEdits.ShouldBe(1);
        tokens.GetSingle("m").ShouldBe(1.0000001f);
        m.Value.ShouldBe(1.0000001f);
    }

    // T01.3.2: GetInt32 never truncates; GetSingle fails only outside float's finite range.
    [Theory]
    [InlineData("Enemy.Spread")]
    [InlineData("Enemy.Big")]
    public void GetInt32_on_a_non_integral_or_out_of_range_number_is_a_FormatException(string path)
    {
        Should.Throw<FormatException>(() => Tokens.GetInt32(path));
        Tokens.TryGetInt32(path, out _).ShouldBeFalse();
    }

    [Fact]
    public void GetSingle_beyond_float_is_a_FormatException()
    {
        Should.Throw<FormatException>(() => Tokens.GetSingle("Enemy.Huge"));
        Tokens.TryGetSingle("Enemy.Huge", out _).ShouldBeFalse();
        Tokens.GetDouble("Enemy.Huge").ShouldBe(1e39);
    }

    [Theory]
    [InlineData("Enemy.Missing")]
    [InlineData("enemy.speed")]
    [InlineData("")]
    [InlineData("Enemy..Speed")]
    [InlineData("Enemy.Speed.")]
    [InlineData("Enemy")]
    [InlineData("color.accent")]
    public void A_missing_or_group_path_is_KeyNotFound(string path)
    {
        var thrown = Should.Throw<KeyNotFoundException>(() => Tokens.GetDouble(path));
        Tokens.TryGetDouble(path, out _).ShouldBeFalse();
        Tokens.TryGetSingle(path, out _).ShouldBeFalse();
        Tokens.TryGetInt32(path, out _).ShouldBeFalse();
        Tokens.TryGetRaw(path, out _).ShouldBeFalse();
        if (path == "color.accent")
        {
            thrown.Message.ShouldContain("color.accent.$root", Case.Sensitive);
        }
    }

    [Theory]
    [InlineData("color.accent.$root")]
    [InlineData("flag")]
    public void A_token_of_another_type_is_InvalidOperation(string path)
    {
        Should.Throw<InvalidOperationException>(() => Tokens.GetDouble(path)).Message.ShouldContain(path == "flag" ? "boolean" : "color", Case.Sensitive);
        Tokens.TryGetDouble(path, out _).ShouldBeFalse();
        Tokens.TryGetSingle(path, out _).ShouldBeFalse();
        Tokens.TryGetInt32(path, out _).ShouldBeFalse();
    }

    // A token in error with no good value: the getter says why, the TryGet returns false.
    [Fact]
    public void A_token_in_error_is_InvalidOperation_naming_the_error()
    {
        Should.Throw<InvalidOperationException>(() => Tokens.GetDouble("Enemy.Bad")).Message.ShouldContain("TypeMismatch", Case.Sensitive);
        Tokens.TryGetDouble("Enemy.Bad", out _).ShouldBeFalse();
        Tokens.TryGetRaw("Enemy.Bad", out _).ShouldBeFalse();
    }

    // D-04: the raw lookup works for every type, numbers included, and follows a whole-value alias to its end.
    [Fact]
    public void Raw_lookup_returns_the_source_text()
    {
        Tokens.GetRaw("color.accent.$root").GetRawText().ShouldBe("{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}");
        Tokens.GetRaw("color.accent.$root").Type.ShouldBe("color");
        Tokens.GetRaw("flag").GetRawText().ShouldBe("true");
        Tokens.GetRaw("flag").Kind.ShouldBe(RawValueKind.True);
        Tokens.GetRaw("Enemy.Alias").GetRawText().ShouldBe("120");
        Tokens.TryGetRaw("Enemy.Spread", out var spread).ShouldBeTrue();
        spread.GetRawText().ShouldBe("1.5");
    }

    [Fact]
    public void A_null_path_is_ArgumentNull()
    {
        Should.Throw<ArgumentNullException>(() => Tokens.GetDouble(null!));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetDouble(null!, out _));
        Should.Throw<ArgumentNullException>(() => Tokens.TryGetSingle(null!, out _));
        Should.Throw<ArgumentNullException>(() => Tokens.GetRaw(null!));
        Should.Throw<ArgumentNullException>(() => Tokens.GetTokens(null!));
    }

    // T02.8.3: the per-frame read allocates nothing on a hit.
    [Fact]
    public void GetSingle_on_a_hit_allocates_nothing()
    {
#if NET
        var tokens = Set("{\"Enemy\": {\"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": 120}}}}");
        var sum = 0f;

        var allocated = Support.Allocation.Least(() =>
        {
            sum = 0f;
            for (var i = 0; i < 1000; i++)
            {
                sum += tokens.GetSingle("Enemy.Boss.Speed");
                tokens.TryGetDouble("Enemy.Boss.Speed", out var value);
                sum += (float)value;
            }
        });

        allocated.ShouldBe(0);
        sum.ShouldBe(240_000f);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }
}

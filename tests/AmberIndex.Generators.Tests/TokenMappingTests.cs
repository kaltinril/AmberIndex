using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using AmberIndex.Generators.TokenMapping;
using AmberIndex.Mapping;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Phase 06 (F06.1 to F06.7): a <c>[TokenMappable]</c> context gets generated <c>Populate</c>, <c>Create</c> and
/// <c>Bind</c> methods that read a type from a token set by the shared mapping rules (plan/done/phase-05-appendix/mapping-rules.md),
/// convert without truncating, report what did not map instead of throwing, compile at C# 9 with nullable warnings as
/// errors, and raise one diagnostic per member they cannot map.
/// </summary>
public sealed class TokenMappingTests
{
    private const string Usings = "using System; using System.Collections.Generic; using AmberIndex; using AmberIndex.Mapping;\n";

    // F06.1: base path, nesting, renaming and an exact match over the policy name.
    [Fact]
    public void Members_match_tokens_below_the_base_path_by_name_and_nesting()
    {
        const string Models = """
            namespace Game
            {
                public sealed class Eye { [TokenName("Spread")] public float SpreadRight { get; set; } public float Blink { get; set; } }
                public sealed class Boss { public double Speed { get; set; } public Eye Eye { get; set; } = new Eye(); [TokenIgnore] public double Cache { get; set; } = 7; }
                [TokenMappable(typeof(Boss))] public static partial class Context { }
            }
            """;
        const string Tokens = """{"Boss": {"Speed": {"$type": "number", "$value": 140}, "Cache": {"$type": "number", "$value": 1}, "Eye": {"Spread": {"$type": "number", "$value": 2.5}}, "Extra": {"$type": "number", "$value": 0}}}""";

        var (target, result) = Populate(Models, Tokens, "Game.Boss", "Boss");

        result.Errors.ShouldBeEmpty();
        ((double)target.Speed).ShouldBe(140);
        ((float)target.Eye.SpreadRight).ShouldBe(2.5f);
        ((double)target.Cache).ShouldBe(7);
        result.AppliedMembers.ShouldBe(["Boss.Speed", "Boss.Eye", "Eye.SpreadRight"]);
        result.UnmatchedMembers.ShouldBe(["Eye.Blink"]);
        result.UnmatchedTokens.ShouldBe(["Boss.Cache", "Boss.Extra"]);
    }

    // An overriding property is the member it overrides, read once (mapping rules, Member selection).
    [Fact]
    public void An_overridden_property_is_one_member()
    {
        const string Models = """
            namespace Game
            {
                public class Base { public virtual double Speed { get; set; } }
                public sealed class Boss : Base { public override double Speed { get; set; } }
                [TokenMappable(typeof(Boss))] public static partial class Context { }
            }
            """;
        const string Tokens = """{"Boss": {"Speed": {"$type": "number", "$value": 140}}}""";

        var (target, result) = Populate(Models, Tokens, "Game.Boss", "Boss");

        result.Errors.ShouldBeEmpty();
        ((double)target.Speed).ShouldBe(140);
        result.AppliedMembers.ShouldBe(["Boss.Speed"]);
    }

    [Fact]
    public void A_naming_policy_matches_a_camel_case_file_and_an_exact_name_wins()
    {
        const string Models = """
            namespace Game
            {
                public sealed class Eye { public float SpreadRight { get; set; } }
                public sealed class Boss { public double Speed { get; set; } public Eye Eye { get; set; } = new Eye(); }
                [TokenMappable(typeof(Boss)), TokenNaming(TokenNamingPolicy.CamelCase)] public static partial class Context { }
            }
            """;
        const string Tokens = """{"boss": {"speed": {"$type": "number", "$value": 1}, "Speed": {"$type": "number", "$value": 2}, "eye": {"spreadRight": {"$type": "number", "$value": 3}}}}""";

        var (target, result) = Populate(Models, Tokens, "Game.Boss", "boss");

        result.Errors.ShouldBeEmpty();
        ((double)target.Speed).ShouldBe(2);
        ((float)target.Eye.SpreadRight).ShouldBe(3f);
        result.UnmatchedTokens.ShouldBe(["boss.speed"]);
    }

    [Fact]
    public void Two_names_that_match_one_member_ignoring_case_are_an_ambiguity_error()
    {
        const string Models = """
            namespace Game
            {
                public sealed class Boss { public double Speed { get; set; } = 5; public double Health { get; set; } }
                [TokenMappable(typeof(Boss)), TokenCaseInsensitive] public static partial class Context { }
            }
            """;
        const string Tokens = """{"speed": {"$type": "number", "$value": 1}, "SPEED": {"$type": "number", "$value": 2}, "HEALTH": {"$type": "number", "$value": 3}}""";

        var (target, result) = Populate(Models, Tokens, "Game.Boss", string.Empty);

        ((double)target.Speed).ShouldBe(5);
        ((double)target.Health).ShouldBe(3);
        result.Errors.Select(e => (e.Kind, e.Path, e.Member)).ShouldBe([(TokenMappingErrorKind.Ambiguous, "Speed", "Boss.Speed")]);
    }

    // F06.2: absolute path, required, converter.
    [Fact]
    public void Attributes_read_an_absolute_path_require_a_token_and_convert()
    {
        const string Models = """
            namespace Game
            {
                public struct Rgb { public byte R; public byte G; public byte B; }
                public sealed class RgbConverter : ITokenConverter<Rgb, TokenColor>
                {
                    public TokenColor ToToken(Rgb value) => throw new NotSupportedException();
                    public Rgb FromToken(TokenColor value) => new Rgb { R = (byte)Math.Round((value.Component0 ?? 0) * 255), G = (byte)Math.Round((value.Component1 ?? 0) * 255), B = (byte)Math.Round((value.Component2 ?? 0) * 255) };
                }
                public sealed class Boss
                {
                    [TokenPath("Shared.Gravity")] public double Gravity { get; set; }
                    [TokenRequired] public double Armor { get; set; } = 4;
                    [TokenConverter(typeof(RgbConverter))] public Rgb Tint { get; set; }
                }
                [TokenMappable(typeof(Boss))] public static partial class Context { }
            }
            """;
        const string Tokens = """{"Shared": {"Gravity": {"$type": "number", "$value": 9.8}}, "Boss": {"Tint": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0.5, 0]}}}}""";

        var (target, result) = Populate(Models, Tokens, "Game.Boss", "Boss");

        ((double)target.Gravity).ShouldBe(9.8);
        ((double)target.Armor).ShouldBe(4);
        ((byte)target.Tint.R).ShouldBe((byte)255);
        ((byte)target.Tint.G).ShouldBe((byte)128);
        result.Errors.Select(e => (e.Kind, e.Path, e.Member)).ShouldBe([(TokenMappingErrorKind.MissingRequired, "Boss.Armor", "Boss.Armor")]);
        Should.Throw<InvalidOperationException>(result.ThrowIfFailed).Message.ShouldContain("Boss.Armor", Case.Sensitive);
    }

    // F06.3: the conversion table; a value that does not fit is an error and the member keeps its value.
    [Theory]
    [InlineData("int", "0", "3", "3")]
    [InlineData("int", "0", "1.5", null)]
    [InlineData("int", "0", "2147483648", null)]
    [InlineData("long", "0", "9223372036854775808", null)]
    [InlineData("long", "0", "-9007199254740992", "-9007199254740992")]
    [InlineData("short", "0", "-32768", "-32768")]
    [InlineData("byte", "0", "300", null)]
    [InlineData("uint", "0", "-1", null)]
    [InlineData("ulong", "0", "18446744073709551616", null)]
    [InlineData("long", "0", "9007199254740993", "9007199254740993")]
    [InlineData("long", "0", "9223372036854775807", "9223372036854775807")]
    [InlineData("long", "0", "-9223372036854775808", "-9223372036854775808")]
    [InlineData("long", "0", "-9223372036854775809", null)]
    [InlineData("long", "0", "9.007199254740993e15", "9007199254740993")]
    [InlineData("long", "0", "1.5", null)]
    [InlineData("long", "0", "12.50e1", "125")]
    [InlineData("long", "0", "1e-400", null)]
    [InlineData("ulong", "0", "18446744073709551615", "18446744073709551615")]
    [InlineData("ulong", "0", "1844674407370955161.5e1", "18446744073709551615")]
    [InlineData("ulong", "0", "-0", "0")]
    [InlineData("ulong", "0", "-1", null)]
    [InlineData("ulong", "0", "1e20", null)]
    [InlineData("ulong", "0", "1e-99999999999999999999", null)]
    [InlineData("ulong", "0", "100e-2", "1")]
    [InlineData("float", "0", "1e300", null)]
    [InlineData("float", "0", "0.25", "0.25")]
    [InlineData("decimal", "0", "0.1", "0.1")]
    [InlineData("decimal", "0", "1e30", null)]
    [InlineData("double", "0", "-0.5", "-0.5")]
    [InlineData("Mood", "Mood.Calm", "5", "5")]
    [InlineData("Mood", "Mood.Calm", "2", null)]
    [InlineData("Mood", "Mood.Calm", "1.5", null)]
    [InlineData("float?", "null", "2", "2")]
    public void A_number_converts_only_when_it_fits(string type, string initial, string json, string? expected)
    {
        var models = "namespace Game { public enum Mood { Calm = 1, Angry = 5, Livid = 5 } public sealed class Boss { public " + type + " Value { get; set; } = " + initial + "; } [TokenMappable(typeof(Boss))] public static partial class Context { } }";
        var tokens = "{\"Value\": {\"$type\": \"number\", \"$value\": " + json + "}}";

        var (target, result) = Populate(models, tokens, "Game.Boss", string.Empty);

        object? value = target.Value;
        var text = value is Enum mood ? Convert.ToInt64(mood, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "null";
        if (expected is null)
        {
            result.Errors.Select(e => (e.Kind, e.Path, e.Member)).ShouldBe([(TokenMappingErrorKind.ConversionFailed, "Value", "Boss.Value")]);
            text.ShouldBe(initial == "Mood.Calm" ? "1" : initial);
        }
        else
        {
            result.Errors.ShouldBeEmpty();
            text.ShouldBe(expected);
        }
    }

    // A float member reads the float the token's text rounds to, as TokenSet.GetSingle does: rounding the double again
    // gives 1f for this text, one float below.
    [Theory]
    [InlineData("float")]
    [InlineData("float?")]
    public void A_float_member_reads_the_float_its_text_rounds_to(string type)
    {
        var models = "namespace Game { public sealed class Boss { public " + type + " Value { get; set; } } [TokenMappable(typeof(Boss))] public static partial class Context { } }";
        const string Tokens = """{"Value": {"$type": "number", "$value": 1.00000005960464477550}}""";

        var (target, result) = Populate(models, Tokens, "Game.Boss", string.Empty);

        result.Errors.ShouldBeEmpty();
        ((float)target.Value).ShouldBe(1.0000001f);
    }

    // 3.4028235e38 is a double above float.MaxValue whose float is float.MaxValue: GetSingle reads it, so the member does.
    [Theory]
    [InlineData("float")]
    [InlineData("float?")]
    public void A_float_member_reads_a_number_just_above_float_MaxValue_as_GetSingle_does(string type)
    {
        var models = "namespace Game { public sealed class Boss { public " + type + " Value { get; set; } } [TokenMappable(typeof(Boss))] public static partial class Context { } }";
        const string Tokens = """{"Value": {"$type": "number", "$value": 3.4028235e38}}""";

        var (target, result) = Populate(models, Tokens, "Game.Boss", string.Empty);

        result.Errors.ShouldBeEmpty();
        ((float)target.Value).ShouldBe(Set(Tokens).GetSingle("Value"));
    }

    [Fact]
    public void Typed_raw_duration_and_font_tokens_read_into_their_members()
    {
        const string Models = """
            namespace Game
            {
                public sealed class Boss
                {
                    public TimeSpan WindUp { get; set; }
                    public TokenDimension Size { get; set; }
                    public TokenColor? Tint { get; set; }
                    public RawTokenValue Flag { get; set; }
                    [TokenType("fontFamily")] public string Font { get; set; } = "";
                    public float Mistyped { get; set; } = 3;
                }
                [TokenMappable(typeof(Boss))] public static partial class Context { }
            }
            """;
        const string Tokens = """
            {
              "WindUp": {"$type": "duration", "$value": {"value": 1.5, "unit": "s"}},
              "Size": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}},
              "Tint": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 1]}},
              "Flag": {"$type": "boolean", "$value": true},
              "Font": {"$type": "fontFamily", "$value": "Inter"},
              "Mistyped": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 1]}}
            }
            """;

        var (target, result) = Populate(Models, Tokens, "Game.Boss", string.Empty);

        ((TimeSpan)target.WindUp).ShouldBe(TimeSpan.FromSeconds(1.5));
        ((TokenDimension)target.Size).ShouldBe(new TokenDimension(4, TokenDimensionUnit.Px));
        ((TokenColor?)target.Tint)!.Value.Component2.ShouldBe(1d);
        ((RawTokenValue)target.Flag).GetRawText().ShouldBe("true");
        ((string)target.Font).ShouldBe("Inter");
        ((float)target.Mistyped).ShouldBe(3f);
        var error = result.Errors.ShouldHaveSingleItem();
        (error.Kind, error.Path, error.Member).ShouldBe((TokenMappingErrorKind.ConversionFailed, "Mistyped", "Boss.Mistyped"));
        error.Message.ShouldContain("'color'", Case.Sensitive);
    }

    // F06.4: a token in error is reported and the member keeps its value.
    [Fact]
    public void A_token_in_error_is_reported_and_the_member_keeps_its_value()
    {
        const string Models = "namespace Game { public sealed class Boss { public double Speed { get; set; } = 3; public double Health { get; set; } } [TokenMappable(typeof(Boss))] public static partial class Context { } }";
        const string Tokens = """{"Speed": {"$type": "number", "$value": "{Missing}"}, "Health": {"$type": "number", "$value": 9}}""";

        var (target, result) = Populate(Models, Tokens, "Game.Boss", string.Empty);

        ((double)target.Speed).ShouldBe(3);
        ((double)target.Health).ShouldBe(9);
        result.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenMappingErrorKind.TokenInError, "Speed")]);
        result.AppliedMembers.ShouldBe(["Boss.Health"]);
    }

    // F06.5: create, records, init members, read-only members and structs.
    [Fact]
    public void Create_builds_records_and_init_members_and_populate_reports_read_only_members()
    {
        const string Models = """
            namespace Game
            {
                public sealed record Limb(double Reach, int Joints) { public double Weight { get; init; } = 2; public double Grip { get; init; } = 6; public double Total => Reach + Weight; }
                public struct Point { public double X; public double Y; }
                [TokenMappable(typeof(Limb)), TokenMappable(typeof(Point))] public static partial class Context { }
            }
            """;
        const string Tokens = """{"Arm": {"Reach": {"$type": "number", "$value": 3}, "Joints": {"$type": "number", "$value": 2}, "Weight": {"$type": "number", "$value": 5}}, "P": {"X": {"$type": "number", "$value": 1}}}""";
        var context = Compile(Models).GetType("Game.Context")!;
        var set = Set(Tokens);

        object?[] create = [set, "Arm", null];
        var created = (TokenMappingResult)Method(context, "Create", typeof(TokenSet), typeof(string), context.Assembly.GetType("Game.Limb")!.MakeByRefType()).Invoke(null, create)!;
        dynamic limb = create[2]!;

        created.Errors.ShouldBeEmpty();
        ((double)limb.Reach).ShouldBe(3);
        ((int)limb.Joints).ShouldBe(2);
        ((double)limb.Weight).ShouldBe(5);
        ((double)limb.Grip).ShouldBe(6);
        created.UnmatchedMembers.ShouldBe(["Limb.Grip"]);

        var populated = (TokenMappingResult)Method(context, "Populate", context.Assembly.GetType("Game.Limb")!, typeof(TokenSet), typeof(string)).Invoke(null, [create[2], set, "Arm"])!;
        populated.AppliedMembers.ShouldBeEmpty();
        populated.UnmatchedMembers.ShouldBe(["Limb.Reach", "Limb.Joints", "Limb.Weight", "Limb.Grip"]);

        var pointType = context.Assembly.GetType("Game.Point")!;
        object?[] byRef = [Activator.CreateInstance(pointType), set, "P"];
        Method(context, "Populate", pointType.MakeByRefType(), typeof(TokenSet), typeof(string)).Invoke(null, byRef);
        ((double)((dynamic)byRef[0]!).X).ShouldBe(1);
    }

    // F06.7: a binding applies again only what a reload changed, keeps the last good value on a broken reload, stops when disposed.
    [Fact]
    public void A_binding_applies_only_the_members_a_reload_changed()
    {
        const string Models = """
            namespace Game
            {
                public sealed class Boss
                {
                    private double speed;
                    public int SpeedSets;
                    public double Speed { get => speed; set { speed = value; SpeedSets++; } }
                    public double Health { get; set; }
                }
                [TokenMappable(typeof(Boss))] public static partial class Context { }
            }
            """;
        var assembly = Compile(Models);
        var context = assembly.GetType("Game.Context")!;
        var set = Set("""{"Boss": {"Speed": {"$type": "number", "$value": 1}, "Health": {"$type": "number", "$value": 10}}}""");
        dynamic boss = Activator.CreateInstance(assembly.GetType("Game.Boss")!)!;

        using var binding = (TokenBinding)Method(context, "Bind", (Type)boss.GetType(), typeof(TokenSet), typeof(string)).Invoke(null, [boss, set, "Boss"])!;
        ((int)boss.SpeedSets).ShouldBe(1);

        set.Reload(0, """{"Boss": {"Speed": {"$type": "number", "$value": 1}, "Health": {"$type": "number", "$value": 20}}}""");
        ((double)boss.Health).ShouldBe(20);
        ((int)boss.SpeedSets).ShouldBe(1);
        binding.Last.AppliedMembers.ShouldBe(["Boss.Health"]);

        set.Reload(0, """{"Boss": {"Speed": {"$type": "number", "$value": "{Nope}"}, "Health": {"$type": "number", "$value": 20}}}""");
        ((double)boss.Speed).ShouldBe(1);
        ((int)boss.SpeedSets).ShouldBe(1);

        binding.Dispose();
        set.Reload(0, """{"Boss": {"Speed": {"$type": "number", "$value": 7}, "Health": {"$type": "number", "$value": 30}}}""");
        ((double)boss.Health).ShouldBe(20);
    }

    // T06.3.2: populating twenty primitive members allocates nothing.
    [Fact]
    public void Populating_twenty_primitive_members_allocates_nothing()
    {
        var members = string.Join(" ", Enumerable.Range(0, 20).Select(i => (i % 4) switch { 0 => "public double M" + i + ";", 1 => "public float M" + i + " { get; set; }", 2 => "public int M" + i + ";", _ => "public long M" + i + " { get; set; }" }));
        var models = "namespace Game { public sealed class Many { " + members + " } [TokenMappable(typeof(Many))] public static partial class Context { }"
            + " public static class Probe { public static long Measure(TokenSet set, Many target) { Context.Populate(target, set, \"Many\"); var before = GC.GetAllocatedBytesForCurrentThread(); var result = Context.Populate(target, set, \"Many\"); var after = GC.GetAllocatedBytesForCurrentThread(); return result.Succeeded ? after - before : -1; } } }";
        var tokens = "{\"Many\": {" + string.Join(", ", Enumerable.Range(0, 20).Select(i => "\"M" + i + "\": {\"$type\": \"number\", \"$value\": " + i + "}")) + "}}";
        var assembly = Compile(models);
        var target = Activator.CreateInstance(assembly.GetType("Game.Many")!);

        var bytes = (long)assembly.GetType("Game.Probe")!.GetMethod("Measure")!.Invoke(null, [Set(tokens), target])!;

        bytes.ShouldBe(0);
        ((long)((dynamic)target!).M19).ShouldBe(19);
    }

    [Theory]
    [InlineData("public object Thing { get; set; } = new object();", "AMB0601")]
    [InlineData("public List<double> Items { get; set; } = new List<double>();", "AMB0601")]
    [InlineData("public bool Flag { get; set; }", "AMB0602")]
    [InlineData("public string Name { get; set; } = \"\";", "AMB0602")]
    [InlineData("[TokenConverter(typeof(string))] public double Bad { get; set; }", "AMB0603")]
    [InlineData("public Model? Self { get; set; }", "AMB0604")]
    [InlineData("[TokenName(\"a.b\")] public double Dotted { get; set; }", "AMB0606")]
    [InlineData("[TokenPath(\"a..b\")] public double Path { get; set; }", "AMB0606")]
    [InlineData("[TokenIgnore, TokenRequired] public double Both { get; set; }", "AMB0607")]
    [InlineData("[TokenName(\"X\"), TokenPath(\"A.X\")] public double Both { get; set; }", "AMB0607")]
    [InlineData("public double Twin { get; set; } [TokenName(\"Twin\")] public double Other { get; set; }", "AMB0608")]
    [InlineData("[TokenType(\"color\")] public double Mistyped { get; set; }", "AMB0609")]
    [InlineData("public sealed class Half : ITokenConverter<double, double> { public double ToToken(double value) => value / 2; public double FromToken(double value) => value * 2; } [TokenConverter(typeof(Half)), TokenType(\"color\")] public double Converted { get; set; }", "AMB0609")]
    public void A_member_the_rules_cannot_map_raises_its_diagnostic(string member, string id)
    {
        var (_, _, diagnostics) = Run(Usings + "namespace Game { public class Model { " + member + " } [TokenMappable(typeof(Model))] public static partial class Context { } }");

        diagnostics.Select(d => d.Id).ShouldBe([id]);
    }

    [Fact]
    public void A_type_with_no_constructor_create_can_use_gets_populate_and_a_warning()
    {
        var (sources, output, diagnostics) = Run(Usings + "namespace Game { public class Model { public Model(int unrelated) { } public double Speed { get; set; } } [TokenMappable(typeof(Model))] public static partial class Context { } }");

        diagnostics.Select(d => (d.Id, d.Severity)).ShouldBe([("AMB0610", DiagnosticSeverity.Warning)]);
        sources.Single().Value.ShouldContain(" Populate(", Case.Sensitive);
        sources.Single().Value.ShouldNotContain(" Create(", Case.Sensitive);
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    // A C# 11 required member must be set in every object initializer Create writes, is a required token (the author
    // insists on a value, and only its token can give one), and gets its default and a MissingRequired problem when the
    // token is missing. A required member with a set accessor is settable by Populate like any other.
    [Fact]
    public void Create_sets_required_members_and_a_required_member_is_a_required_token()
    {
        const string Models = """
            namespace Game
            {
                public sealed class Boss
                {
                    public required double Speed { get; set; }
                    public required double Armor { get; init; } = 4;
                    public double Health { get; init; } = 10;
                }
                [TokenMappable(typeof(Boss))] public static partial class Context { }
            }
            """;
        var context = Compile(Models, LanguageVersion.CSharp11).GetType("Game.Context")!;
        var bossType = context.Assembly.GetType("Game.Boss")!;

        object?[] create = [Set("""{"Speed": {"$type": "number", "$value": 3}}"""), string.Empty, null];
        var created = (TokenMappingResult)Method(context, "Create", typeof(TokenSet), typeof(string), bossType.MakeByRefType()).Invoke(null, create)!;
        dynamic boss = create[2]!;

        ((double)boss.Speed).ShouldBe(3);
        ((double)boss.Armor).ShouldBe(0);
        ((double)boss.Health).ShouldBe(10);
        created.Errors.Select(e => (e.Kind, e.Path, e.Member)).ShouldBe([(TokenMappingErrorKind.MissingRequired, "Armor", "Boss.Armor")]);
        created.UnmatchedMembers.ShouldBe(["Boss.Health"]);

        var tokens = Set("""{"Speed": {"$type": "number", "$value": 9}, "Armor": {"$type": "number", "$value": 1}}""");
        var populated = (TokenMappingResult)Method(context, "Populate", bossType, typeof(TokenSet), typeof(string)).Invoke(null, [boss, tokens, string.Empty])!;

        ((double)boss.Speed).ShouldBe(9);
        ((double)boss.Armor).ShouldBe(0);
        populated.Errors.ShouldBeEmpty();
        populated.AppliedMembers.ShouldBe(["Boss.Speed"]);
        populated.UnmatchedMembers.ShouldBe(["Boss.Armor", "Boss.Health"]);
    }

    // A required member that is not mapped has no value Create could give it, so the type gets Populate only and a
    // warning naming the member, unless the constructor Create uses carries [SetsRequiredMembers].
    [Fact]
    public void A_required_member_create_cannot_set_is_a_warning_unless_the_constructor_sets_required_members()
    {
        const string Ignored = "namespace Game { public sealed class Model { [TokenIgnore] public required double Seed { get; set; } public double Speed { get; set; } } [TokenMappable(typeof(Model))] public static partial class Context { } }";
        var (sources, output, diagnostics) = Run(Usings + Ignored, LanguageVersion.CSharp11);

        diagnostics.Select(d => (d.Id, d.Severity)).ShouldBe([("AMB0614", DiagnosticSeverity.Warning)]);
        diagnostics.Single().GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("'Seed'", Case.Sensitive);
        sources.Single().Value.ShouldContain(" Populate(", Case.Sensitive);
        sources.Single().Value.ShouldNotContain(" Create(", Case.Sensitive);
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        const string Sets = "namespace Game { public sealed class Model { [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Model() { Seed = 7; } [TokenIgnore] public required double Seed { get; set; } public double Speed { get; set; } } [TokenMappable(typeof(Model))] public static partial class Context { } }";
        var context = Compile(Sets, LanguageVersion.CSharp11).GetType("Game.Context")!;
        object?[] create = [Set("""{"Speed": {"$type": "number", "$value": 3}}"""), string.Empty, null];
        var created = (TokenMappingResult)Method(context, "Create", typeof(TokenSet), typeof(string), context.Assembly.GetType("Game.Model")!.MakeByRefType()).Invoke(null, create)!;
        dynamic model = create[2]!;

        created.Errors.ShouldBeEmpty();
        ((double)model.Seed).ShouldBe(7);
        ((double)model.Speed).ShouldBe(3);
    }

    // The compiler demands a required member in the initializer even when the constructor took it as a parameter, and
    // the initializer runs after the constructor: the token's value stands, not what the constructor made of it.
    [Fact]
    public void A_required_member_that_is_a_constructor_parameter_takes_its_token_over_the_constructor()
    {
        const string Models = "namespace Game { public sealed class Doubled { public Doubled(int x) { X = x * 2; } public required int X { get; init; } } [TokenMappable(typeof(Doubled))] public static partial class Context { } }";
        var context = Compile(Models, LanguageVersion.CSharp11).GetType("Game.Context")!;

        object?[] create = [Set("""{"X": {"$type": "number", "$value": 3}}"""), string.Empty, null];
        var created = (TokenMappingResult)Method(context, "Create", typeof(TokenSet), typeof(string), context.Assembly.GetType("Game.Doubled")!.MakeByRefType()).Invoke(null, create)!;
        dynamic doubled = create[2]!;

        created.Errors.ShouldBeEmpty();
        ((int)doubled.X).ShouldBe(3);
    }

    // AMB0608 covers the policy name too: under a policy, Speed also reads "speed", which [TokenName("speed")] reads.
    [Fact]
    public void A_policy_name_another_member_reads_is_a_duplicate()
    {
        var (_, _, diagnostics) = Run(Usings + "namespace Game { public class Model { public double Speed { get; set; } [TokenName(\"speed\")] public double Other { get; set; } } [TokenMappable(typeof(Model)), TokenNaming(TokenNamingPolicy.CamelCase)] public static partial class Context { } }");

        diagnostics.Select(d => d.Id).ShouldBe(["AMB0608"]);
        var message = diagnostics.Single().GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        message.ShouldContain("'Speed' and 'Other'", Case.Sensitive);
        message.ShouldContain("both read 'speed'", Case.Sensitive);
    }

    // A struct is created with its parameterless constructor (declared, else its default value) and never a parameterized
    // one, so a get-only member of a struct is unmatched; AmberIndex.Reflection follows the same rule.
    [Fact]
    public void Create_builds_a_struct_with_its_parameterless_constructor_never_a_parameterized_one()
    {
        const string Models = """
            namespace Game
            {
                public readonly struct Size
                {
                    public Size(double width, double height) { Width = width; Height = height; }
                    public double Width { get; }
                    public double Height { get; }
                }
                [TokenMappable(typeof(Size))] public static partial class Context { }
            }
            """;
        var (sources, _, diagnostics) = Run(Usings + Models);
        diagnostics.ShouldBeEmpty();
        sources.Single().Value.ShouldContain("var value = new global::Game.Size();", Case.Sensitive);
        sources.Single().Value.ShouldNotContain("new global::Game.Size(__a", Case.Sensitive);

        var context = Compile(Models).GetType("Game.Context")!;
        object?[] create = [Set("""{"Width": {"$type": "number", "$value": 3}, "Height": {"$type": "number", "$value": 4}}"""), string.Empty, null];
        var created = (TokenMappingResult)Method(context, "Create", typeof(TokenSet), typeof(string), context.Assembly.GetType("Game.Size")!.MakeByRefType()).Invoke(null, create)!;
        dynamic size = create[2]!;

        ((double)size.Width).ShouldBe(0);
        ((double)size.Height).ShouldBe(0);
        created.Errors.ShouldBeEmpty();
        created.UnmatchedMembers.ShouldBe(["Size.Width", "Size.Height"]);
    }

    // T06.6.1: the generated source, pinned.
    [Fact]
    public void The_generated_source_is_pinned()
    {
        var (sources, output, diagnostics) = Run(Usings + SnapshotModel);

        diagnostics.ShouldBeEmpty();
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();
        sources.Keys.ShouldBe(["Game.Context.TokenMapping.g.cs"]);
        sources.Single().Value.ShouldBe(Snapshot.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
    }

    [Fact]
    public void The_Unity_build_generates_what_the_default_build_generates()
    {
        var source = Usings + SnapshotModel;
        var expected = Run(source).Sources.Single().Value;
        var driver = CSharpGeneratorDriver.Create([UnityGenerator()], parseOptions: new CSharpParseOptions(LanguageVersion.CSharp9))
            .RunGenerators(GeneratorHarness.Compilation(source), TestContext.Current.CancellationToken);

        driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString().ShouldBe(expected);
    }

    private const string SnapshotModel = """
        namespace Game
        {
            public sealed class Eye { [TokenName("Spread")] public float SpreadRight { get; set; } }
            public sealed class Model { public int Health { get; set; } public Eye? Eye { get; set; } }
            [TokenMappable(typeof(Model))] public static partial class Context { }
        }
        """;

    private const string Snapshot = """
        // <auto-generated/>
        // Generated by AmberIndex.Generators (token to object). Do not edit.
        #nullable enable

        namespace Game
        {
            static partial class Context
            {
                private static readonly global::AmberIndex.Mapping.TokenMappingShape __Shape1 = new global::AmberIndex.Mapping.TokenMappingShape(
                    new string[] { "Eye.SpreadRight" },
                    new string?[] { "Spread" },
                    new string?[] { null },
                    new global::AmberIndex.Mapping.TokenMappingShape?[] { null },
                    false);

                private static readonly global::AmberIndex.Mapping.TokenMappingShape __Shape0 = new global::AmberIndex.Mapping.TokenMappingShape(
                    new string[] { "Model.Health", "Model.Eye" },
                    new string?[] { "Health", "Eye" },
                    new string?[] { null, null },
                    new global::AmberIndex.Mapping.TokenMappingShape?[] { null, __Shape1 },
                    false);

                /// <summary>Reads <paramref name="target"/>'s members from the tokens below <paramref name="basePath"/>; a member with no token keeps its value.</summary>
                /// <param name="target">The object to fill.</param>
                /// <param name="set">The token set to read.</param>
                /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
                /// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>
                public static global::AmberIndex.Mapping.TokenMappingResult Populate(global::Game.Model target, global::AmberIndex.TokenSet set, string basePath)
                {
                    if (target is null)
                    {
                        throw new global::System.ArgumentNullException(nameof(target));
                    }

                    if (set is null)
                    {
                        throw new global::System.ArgumentNullException(nameof(set));
                    }

                    if (basePath is null)
                    {
                        throw new global::System.ArgumentNullException(nameof(basePath));
                    }

                    var scope = set.Scope(basePath);
                    var c = new global::AmberIndex.Mapping.TokenMappingCollector(null);
                    __Read0(target, set, scope, 0, ref c);
                    return c.ToResult(__Shape0, scope);
                }

                /// <summary>Creates a <see cref="Game.Model"/> from the tokens below <paramref name="basePath"/>; a member with no token keeps its default.</summary>
                /// <param name="set">The token set to read.</param>
                /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
                /// <param name="value">The new object.</param>
                /// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>
                public static global::AmberIndex.Mapping.TokenMappingResult Create(global::AmberIndex.TokenSet set, string basePath, out global::Game.Model value)
                {
                    if (set is null)
                    {
                        throw new global::System.ArgumentNullException(nameof(set));
                    }

                    if (basePath is null)
                    {
                        throw new global::System.ArgumentNullException(nameof(basePath));
                    }

                    var scope = set.Scope(basePath);
                    var c = new global::AmberIndex.Mapping.TokenMappingCollector(null);
                    value = __Create0(set, scope, 0, ref c);
                    return c.ToResult(__Shape0, scope);
                }

                /// <summary>Populates <paramref name="target"/>, then after each change to <paramref name="set"/> reads again the members whose tokens changed, on the thread that changed it, until the binding is disposed.</summary>
                /// <param name="target">The object to keep up to date.</param>
                /// <param name="set">The token set to follow.</param>
                /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
                /// <returns>The binding; dispose it to stop following the set.</returns>
                public static global::AmberIndex.Mapping.TokenBinding Bind(global::Game.Model target, global::AmberIndex.TokenSet set, string basePath)
                {
                    var initial = Populate(target, set, basePath);
                    return new global::AmberIndex.Mapping.TokenBinding(set, e =>
                    {
                        var scope = set.Scope(basePath);
                        var c = new global::AmberIndex.Mapping.TokenMappingCollector(e);
                        __Read0(target, set, scope, 0, ref c);
                        return c.ToResult(__Shape0, scope);
                    }, initial);
                }

                private static void __Read1(global::Game.Eye target, global::AmberIndex.TokenSet set, global::AmberIndex.TokenScope scope, int at, ref global::AmberIndex.Mapping.TokenMappingCollector c)
                {
                    {
                        if (c.Find(scope, "Spread", null, false, false, at, "Eye.SpreadRight", out var __n) && c.ReadSingle(scope, __n, at, "Eye.SpreadRight", out var __v))
                        {
                            target.SpreadRight = __v;
                        }
                    }
                }

                private static global::Game.Eye __Create1(global::AmberIndex.TokenSet set, global::AmberIndex.TokenScope scope, int at, ref global::AmberIndex.Mapping.TokenMappingCollector c)
                {
                    var value = new global::Game.Eye();
                    __Read1(value, set, scope, at, ref c);
                    return value;
                }

                private static void __Read0(global::Game.Model target, global::AmberIndex.TokenSet set, global::AmberIndex.TokenScope scope, int at, ref global::AmberIndex.Mapping.TokenMappingCollector c)
                {
                    {
                        if (c.Find(scope, "Health", null, false, false, at, "Model.Health", out var __n) && c.ReadNumber(scope, __n, at, "Model.Health", out var __v) && c.Whole(scope, __n, at, "Model.Health", __v, -2147483648d, 2147483648d, "int"))
                        {
                            target.Health = (int)__v;
                        }
                    }
                    {
                        if (c.Find(scope, "Eye", null, false, false, at + 1, "Model.Eye", out var __n) && c.Group(scope, __n, at + 1, "Model.Eye", out var __g))
                        {
                            var __o = target.Eye;
                            if (__o is null)
                            {
                                target.Eye = __Create1(set, __g, at + 2, ref c);
                            }
                            else
                            {
                                __Read1(__o, set, __g, at + 2, ref c);
                            }
                        }
                    }
                }

                private static global::Game.Model __Create0(global::AmberIndex.TokenSet set, global::AmberIndex.TokenScope scope, int at, ref global::AmberIndex.Mapping.TokenMappingCollector c)
                {
                    var value = new global::Game.Model();
                    __Read0(value, set, scope, at, ref c);
                    return value;
                }
            }
        }
        """;

    internal static Assembly Compile(string models, LanguageVersion version = LanguageVersion.CSharp9)
    {
        var (_, output, diagnostics) = Run(Usings + models, version);
        diagnostics.ShouldBeEmpty();
        using var stream = new MemoryStream();
        var emitted = output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Success.ShouldBeTrue(string.Join("\n", emitted.Diagnostics));
        emitted.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();
        return Assembly.Load(stream.ToArray());
    }

    internal static TokenSet Set(params string[] layers)
    {
        var set = new TokenSet();
        foreach (var layer in layers)
        {
            set.AddLayer(TokenDocument.Load(layer));
        }

        return set;
    }

    internal static MethodInfo Method(Type context, string name, params Type[] parameters) =>
        context.GetMethod(name, parameters) ?? throw new InvalidOperationException(name + " was not generated.");

    private static (dynamic Target, TokenMappingResult Result) Populate(string models, string tokens, string type, string basePath)
    {
        var assembly = Compile(models);
        var targetType = assembly.GetType(type)!;
        var target = Activator.CreateInstance(targetType)!;
        var context = assembly.GetTypes().Single(t => t.Name == "Context");
        var result = (TokenMappingResult)Method(context, "Populate", targetType, typeof(TokenSet), typeof(string)).Invoke(null, [target, Set(tokens), basePath])!;
        return (target, result);
    }

    // C# 9 (which Unity compiles) unless a test needs a newer feature in the consumer's source; a compilation holds one
    // language version, so the generated source is parsed at the same one.
    private static (System.Collections.Generic.Dictionary<string, string> Sources, Compilation Output, ImmutableArray<Diagnostic> Diagnostics) Run(string source, LanguageVersion version = LanguageVersion.CSharp9)
    {
        var driver = CSharpGeneratorDriver.Create([new TokenMappingGenerator().AsSourceGenerator()], parseOptions: new CSharpParseOptions(version))
            .RunGeneratorsAndUpdateCompilation(GeneratorHarness.Compilation(version, source), out var output, out var diagnostics, TestContext.Current.CancellationToken);
        var sources = driver.GetRunResult().Results.Single().GeneratedSources.ToDictionary(s => s.HintName, s => s.SourceText.ToString());
        return (sources, output, diagnostics);
    }

    private static ISourceGenerator UnityGenerator()
    {
        var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Release" : "Debug";
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AmberIndex.slnx")))
        {
            directory = directory.Parent;
        }

        var path = Path.Combine(directory!.FullName, "src", "AmberIndex.Generators", "bin", configuration, "roslyn3.8", "netstandard2.0", "AmberIndex.Generators.dll");
        File.Exists(path).ShouldBeTrue(path);
        var context = new UnityLoadContext(path);
        var type = context.LoadFromAssemblyPath(path).GetType("AmberIndex.Generators.TokenMapping.TokenMappingGenerator", throwOnError: true)!;
        return (ISourceGenerator)Activator.CreateInstance(type)!;
    }

    private sealed class UnityLoadContext(string path) : System.Runtime.Loader.AssemblyLoadContext(isCollectible: true)
    {
        private readonly string directory = Path.GetDirectoryName(path)!;

        protected override Assembly? Load(AssemblyName name)
        {
            var local = Path.Combine(directory, name.Name + ".dll");
            return name.Name is "AmberIndex.Generators" && File.Exists(local) ? LoadFromAssemblyPath(local) : null;
        }
    }
}

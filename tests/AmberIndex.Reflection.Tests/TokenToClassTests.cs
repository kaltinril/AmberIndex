using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Mapping;
using AmberIndex.Reflection.Tests.Support;
using Shouldly;
using Xunit;
using Ambiguity = AmberIndex.Reflection.Tests.Models.Ambiguity;
using Attributes = AmberIndex.Reflection.Tests.Models.Attributes;
using BindingModels = AmberIndex.Reflection.Tests.Models.Binding;
using Boss = AmberIndex.Reflection.Tests.Models.Boss;
using Conversion = AmberIndex.Reflection.Tests.Models.Conversion;
using InError = AmberIndex.Reflection.Tests.Models.InError;
using Many = AmberIndex.Reflection.Tests.Models.Many;
using Matching = AmberIndex.Reflection.Tests.Models.Matching;
using NotCreatable = AmberIndex.Reflection.Tests.Models.NotCreatable;
using ReadOverrides = AmberIndex.Reflection.Tests.Models.ReadOverrides;
using Policy = AmberIndex.Reflection.Tests.Models.Policy;
using Records = AmberIndex.Reflection.Tests.Models.Records;
using Required = AmberIndex.Reflection.Tests.Models.Required;
using Snapshot = AmberIndex.Reflection.Tests.Models.Snapshot;
using Typed = AmberIndex.Reflection.Tests.Models.Typed;
using Unreadable = AmberIndex.Reflection.Tests.Models.Unreadable;

namespace AmberIndex.Reflection.Tests;

/// <summary>
/// Phase 20, F20.2 (T20.2.1, T20.2.2): the reflection route maps every Phase 06 generator test type as the generated
/// mapper does: the same member values, the same applied and unmatched members and tokens, and the same errors with the
/// same messages; a live binding applies the same members after each reload; a type the generator would not compile
/// throws, naming the generator's diagnostic.
/// </summary>
public sealed class TokenToClassTests
{
    private static readonly TokenReflectionContext Reflection = new();

    // TokenMappingTests.Members_match_tokens_below_the_base_path_by_name_and_nesting.
    [Fact]
    public void Members_match_tokens_below_the_base_path_by_name_and_nesting()
    {
        var set = Set("""{"Boss": {"Speed": {"$type": "number", "$value": 140}, "Cache": {"$type": "number", "$value": 1}, "Eye": {"Spread": {"$type": "number", "$value": 2.5}}, "Extra": {"$type": "number", "$value": 0}}}""");

        var (reflected, generated) = Both(new Matching.Boss(), new Matching.Boss(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Matching.Context.Populate(t, set, b), "Boss");

        reflected.AppliedMembers.ShouldBe(["Boss.Speed", "Boss.Eye", "Eye.SpreadRight"]);
        reflected.UnmatchedTokens.ShouldBe(["Boss.Cache", "Boss.Extra"]);
    }

    // TokenMappingTests.An_overridden_property_is_one_member.
    [Fact]
    public void An_overridden_property_is_one_member_as_the_generated_mapper_reads_it()
    {
        var set = Set("""{"Boss": {"Speed": {"$type": "number", "$value": 140}}}""");

        var (reflected, _) = Both(new ReadOverrides.Boss(), new ReadOverrides.Boss(), (t, b) => Reflection.Populate(t, set, b), (t, b) => ReadOverrides.Context.Populate(t, set, b), "Boss");

        reflected.AppliedMembers.ShouldBe(["Boss.Speed"]);
    }

    // An override of one accessor keeps the other from the base, so the member is still read.
    [Fact]
    public void An_override_of_one_accessor_is_still_read_as_the_generated_mapper_reads_it()
    {
        var set = Set("""{"Speed": {"$type": "number", "$value": 140}, "Range": {"$type": "number", "$value": 9}}""");

        var (reflected, _) = Both(new ReadOverrides.Partial(), new ReadOverrides.Partial(), (t, b) => Reflection.Populate(t, set, b), (t, b) => ReadOverrides.Context.Populate(t, set, b), string.Empty);

        reflected.AppliedMembers.ShouldBe(["Partial.Speed", "Partial.Range"]);
        reflected.UnmatchedMembers.ShouldBeEmpty();
    }

    [Fact]
    public void A_naming_policy_from_the_context_matches_a_camel_case_file_and_an_exact_name_wins()
    {
        var set = Set("""{"boss": {"speed": {"$type": "number", "$value": 1}, "Speed": {"$type": "number", "$value": 2}, "eye": {"spreadRight": {"$type": "number", "$value": 3}}}}""");
        var context = TokenReflectionContext.FromAttributes(typeof(Policy.Context));

        var (reflected, _) = Both(new Policy.Boss(), new Policy.Boss(), (t, b) => context.Populate(t, set, b), (t, b) => Policy.Context.Populate(t, set, b), "boss");

        reflected.UnmatchedTokens.ShouldBe(["boss.speed"]);
    }

    [Fact]
    public void Two_names_that_match_one_member_ignoring_case_are_the_same_ambiguity_error()
    {
        var set = Set("""{"speed": {"$type": "number", "$value": 1}, "SPEED": {"$type": "number", "$value": 2}, "HEALTH": {"$type": "number", "$value": 3}}""");
        var context = TokenReflectionContext.FromAttributes(typeof(Ambiguity.Context));
        context.IgnoreCase.ShouldBeTrue();

        var (reflected, _) = Both(new Ambiguity.Boss(), new Ambiguity.Boss(), (t, b) => context.Populate(t, set, b), (t, b) => Ambiguity.Context.Populate(t, set, b), string.Empty);

        reflected.Errors.ShouldHaveSingleItem().Kind.ShouldBe(TokenMappingErrorKind.Ambiguous);
    }

    // TokenMappingTests.Attributes_read_an_absolute_path_require_a_token_and_convert, plus a converter that throws.
    [Fact]
    public void Attributes_read_an_absolute_path_require_a_token_and_convert_as_generated_code_does()
    {
        var set = Set("""{"Shared": {"Gravity": {"$type": "number", "$value": 9.8}}, "Boss": {"Tint": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0.5, 0]}}, "Checked": {"$type": "number", "$value": -3}}}""");
        var reflectedBoss = new Attributes.Boss();

        var (reflected, _) = Both(reflectedBoss, new Attributes.Boss(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Attributes.Context.Populate(t, set, b), "Boss");

        reflectedBoss.Tint.G.ShouldBe((byte)128);
        reflected.Errors.Count.ShouldBe(2);
        reflected.Errors[1].Message.ShouldContain("The converter failed: No negative speeds.", Case.Sensitive);
    }

    public static TheoryData<string, string> Numbers => new()
    {
        { "int", "3" }, { "int", "1.5" }, { "int", "2147483648" }, { "long", "9223372036854775808" }, { "long", "-9007199254740992" },
        { "short", "-32768" }, { "short", "32768" }, { "byte", "300" }, { "byte", "255" }, { "sbyte", "-129" }, { "sbyte", "-128" },
        { "ushort", "65535" }, { "uint", "-1" }, { "uint", "4294967295" }, { "ulong", "18446744073709551616" }, { "ulong", "9007199254740993" },
        { "float", "1e300" }, { "float", "0.25" }, { "float", "-3.4028234663852886E+38" }, { "decimal", "0.1" }, { "decimal", "1e30" },
        { "double", "-0.5" }, { "Mood", "5" }, { "Mood", "2" }, { "Mood", "1.5" }, { "Mood", "-0" }, { "Wide", "0" },
        { "Wide", "18446744073709551615" }, { "float?", "2" }, { "float?", "1e39" }, { "int", "\"{Missing}\"" },
    };

    // TokenMappingTests.A_number_converts_only_when_it_fits, through both routes.
    [Theory]
    [MemberData(nameof(Numbers))]
    public void A_number_converts_only_when_it_fits_as_generated_code_decides(string type, string json)
    {
        var set = Set("{\"Value\": {\"$type\": \"number\", \"$value\": " + json + "}}");

        switch (type)
        {
            case "int": Both(new Conversion.IntBox(), new Conversion.IntBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "long": Both(new Conversion.LongBox(), new Conversion.LongBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "short": Both(new Conversion.ShortBox(), new Conversion.ShortBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "byte": Both(new Conversion.ByteBox(), new Conversion.ByteBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "sbyte": Both(new Conversion.SByteBox(), new Conversion.SByteBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "ushort": Both(new Conversion.UShortBox(), new Conversion.UShortBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "uint": Both(new Conversion.UIntBox(), new Conversion.UIntBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "ulong": Both(new Conversion.ULongBox(), new Conversion.ULongBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "float": Both(new Conversion.FloatBox(), new Conversion.FloatBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "decimal": Both(new Conversion.DecimalBox(), new Conversion.DecimalBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "double": Both(new Conversion.DoubleBox(), new Conversion.DoubleBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "Mood": Both(new Conversion.MoodBox(), new Conversion.MoodBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            case "Wide": Both(new Conversion.WideBox(), new Conversion.WideBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
            default: Both(new Conversion.NullableFloatBox(), new Conversion.NullableFloatBox(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty); break;
        }
    }

    // A float member reads the float the token's text rounds to through both routes, as TokenSet.GetSingle does: rounding
    // the double again gives 1f for this text, one float below.
    [Fact]
    public void A_float_member_reads_the_float_its_text_rounds_to_as_generated_code_reads_it()
    {
        var set = Set("""{"Value": {"$type": "number", "$value": 1.00000005960464477550}}""");
        var (reflectedFloat, generatedFloat) = (new Conversion.FloatBox(), new Conversion.FloatBox());
        var (reflectedNullable, generatedNullable) = (new Conversion.NullableFloatBox(), new Conversion.NullableFloatBox());

        var (floatResult, _) = Both(reflectedFloat, generatedFloat, (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty);
        var (nullableResult, _) = Both(reflectedNullable, generatedNullable, (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty);

        floatResult.Errors.ShouldBeEmpty();
        nullableResult.Errors.ShouldBeEmpty();
        reflectedFloat.Value.ShouldBe(set.GetSingle("Value"));
        reflectedFloat.Value.ShouldBe(1.0000001f);
        reflectedNullable.Value.ShouldBe(1.0000001f);
    }

    // 3.4028235e38 is a double above float.MaxValue whose float is float.MaxValue: both routes read what GetSingle reads.
    [Fact]
    public void A_float_member_reads_a_number_just_above_float_MaxValue_as_GetSingle_does()
    {
        var set = Set("""{"Value": {"$type": "number", "$value": 3.4028235e38}}""");
        var (reflectedFloat, generatedFloat) = (new Conversion.FloatBox(), new Conversion.FloatBox());
        var (reflectedNullable, generatedNullable) = (new Conversion.NullableFloatBox(), new Conversion.NullableFloatBox());

        var (floatResult, _) = Both(reflectedFloat, generatedFloat, (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty);
        var (nullableResult, _) = Both(reflectedNullable, generatedNullable, (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty);

        floatResult.Errors.ShouldBeEmpty();
        nullableResult.Errors.ShouldBeEmpty();
        reflectedFloat.Value.ShouldBe(set.GetSingle("Value"));
        reflectedNullable.Value.ShouldBe(set.GetSingle("Value"));
    }

    // A long or ulong reads from the token's digits through both routes, never through a double: exact past 2^53, and a
    // fraction or a value past the type's range is a ConversionFailed error, never rounded.
    [Theory]
    [InlineData("long", "9007199254740993", "9007199254740993")]
    [InlineData("long", "-9223372036854775808", "-9223372036854775808")]
    [InlineData("long", "9.007199254740993e15", "9007199254740993")]
    [InlineData("long", "9223372036854775808", null)]
    [InlineData("long", "2.5", null)]
    [InlineData("ulong", "18446744073709551615", "18446744073709551615")]
    [InlineData("ulong", "9007199254740993", "9007199254740993")]
    [InlineData("ulong", "18446744073709551616", null)]
    [InlineData("ulong", "-1", null)]
    public void A_long_or_ulong_reads_its_exact_digits_as_generated_code_reads_them(string type, string json, string? expected)
    {
        var set = Set("{\"Value\": {\"$type\": \"number\", \"$value\": " + json + "}}");

        TokenMappingResult result;
        string value;
        if (type == "long")
        {
            var (reflectedTarget, generatedTarget) = (new Conversion.LongBox(), new Conversion.LongBox());
            (result, _) = Both(reflectedTarget, generatedTarget, (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty);
            generatedTarget.Value.ShouldBe(reflectedTarget.Value);
            value = reflectedTarget.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            var (reflectedTarget, generatedTarget) = (new Conversion.ULongBox(), new Conversion.ULongBox());
            (result, _) = Both(reflectedTarget, generatedTarget, (t, b) => Reflection.Populate(t, set, b), (t, b) => Conversion.Context.Populate(t, set, b), string.Empty);
            generatedTarget.Value.ShouldBe(reflectedTarget.Value);
            value = reflectedTarget.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (expected is null)
        {
            result.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenMappingErrorKind.ConversionFailed, "Value")]);
            value.ShouldBe("0");
        }
        else
        {
            result.Errors.ShouldBeEmpty();
            value.ShouldBe(expected);
        }
    }

    // TokenMappingTests.Typed_raw_duration_and_font_tokens_read_into_their_members, widened to every value type and dictionary kind.
    [Fact]
    public void Typed_raw_duration_font_and_dictionary_tokens_read_as_generated_code_reads_them()
    {
        var set = Set("""
            {
              "WindUp": {"$type": "duration", "$value": {"value": 1.5, "unit": "s"}},
              "Size": {"$type": "dimension", "$value": {"value": 4, "unit": "px"}},
              "Tint": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 1]}},
              "Flag": {"$type": "boolean", "$value": true},
              "Font": {"$type": "fontFamily", "$value": "Inter"},
              "Mistyped": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 1]}},
              "Duration": {"$type": "duration", "$value": {"value": 200, "unit": "ms"}},
              "Weight": {"$type": "fontWeight", "$value": "bold"},
              "Family": {"$type": "fontFamily", "$value": ["Inter", "sans-serif"]},
              "Curve": {"$type": "cubicBezier", "$value": [0.5, 0, 1, 1]},
              "Stroke": {"$type": "strokeStyle", "$value": "dashed"},
              "Border": {"$type": "border", "$value": {"color": {"colorSpace": "srgb", "components": [1, 0, 0]}, "width": {"value": 1, "unit": "px"}, "style": "solid"}},
              "Transition": {"$type": "transition", "$value": {"duration": {"value": 1, "unit": "s"}, "delay": {"value": 0, "unit": "ms"}, "timingFunction": [0, 0, 1, 1]}},
              "Shadow": {"$type": "shadow", "$value": {"color": {"colorSpace": "srgb", "components": [0, 0, 0]}, "offsetX": {"value": 1, "unit": "px"}, "offsetY": {"value": 2, "unit": "px"}, "blur": {"value": 3, "unit": "px"}, "spread": {"value": 0, "unit": "px"}}},
              "Gradient": {"$type": "gradient", "$value": [{"color": {"colorSpace": "srgb", "components": [0, 0, 0]}, "position": 0}, {"color": {"colorSpace": "srgb", "components": [1, 1, 1]}, "position": 1}]},
              "Typography": {"$type": "typography", "$value": {"fontFamily": "Inter", "fontSize": {"value": 16, "unit": "px"}, "fontWeight": 400, "letterSpacing": {"value": 0, "unit": "px"}, "lineHeight": 1.5}},
              "Gaps": {"Small": {"$type": "dimension", "$value": {"value": 2, "unit": "px"}}, "Bad": {"$type": "number", "$value": 1}},
              "Weights": {"A": {"$type": "number", "$value": 1}, "B": {"$type": "number", "$value": 2}},
              "Extra": {"C": {"$type": "number", "$value": 3}}
            }
            """);

        var (reflected, _) = Both(new Typed.Boss(), new Typed.Boss(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Typed.Context.Populate(t, set, b), string.Empty);

        reflected.Errors.Count.ShouldBe(2);
    }

    [Fact]
    public void A_token_in_error_is_reported_and_the_member_keeps_its_value_as_generated_code_does()
    {
        var set = Set("""{"Speed": {"$type": "number", "$value": "{Missing}"}, "Health": {"$type": "number", "$value": 9}}""");

        var (reflected, _) = Both(new InError.Boss(), new InError.Boss(), (t, b) => Reflection.Populate(t, set, b), (t, b) => InError.Context.Populate(t, set, b), string.Empty);

        reflected.AppliedMembers.ShouldBe(["Boss.Health"]);
    }

    // TokenMappingTests.Create_builds_records_and_init_members_and_populate_reports_read_only_members.
    [Fact]
    public void Create_builds_records_and_init_members_and_populate_reports_read_only_members_as_generated_code_does()
    {
        var set = Set("""{"Arm": {"Reach": {"$type": "number", "$value": 3}, "Joints": {"$type": "number", "$value": 2}, "Weight": {"$type": "number", "$value": 5}}, "P": {"X": {"$type": "number", "$value": 1}}}""");

        var reflectedCreate = Reflection.Create(set, "Arm", out Records.Limb reflectedLimb);
        var generatedCreate = Records.Context.Create(set, "Arm", out Records.Limb generatedLimb);
        Same.Result(reflectedCreate, generatedCreate);
        Same.State(reflectedLimb, generatedLimb);
        reflectedLimb.ShouldBe(new Records.Limb(3, 2) { Weight = 5 });
        reflectedCreate.UnmatchedMembers.ShouldBe(["Limb.Grip"]);

        Both(reflectedLimb, generatedLimb, (t, b) => Reflection.Populate(t, set, b), (t, b) => Records.Context.Populate(t, set, b), "Arm")
            .Reflected.UnmatchedMembers.ShouldBe(["Limb.Reach", "Limb.Joints", "Limb.Weight", "Limb.Grip"]);

        var reflectedPoint = default(Records.Point);
        var generatedPoint = default(Records.Point);
        Same.Result(Reflection.Populate(ref reflectedPoint, set, "P"), Records.Context.Populate(ref generatedPoint, set, "P"));
        reflectedPoint.X.ShouldBe(1);
        Same.State(reflectedPoint, generatedPoint);

        Same.Result(Reflection.Create(set, "P", out Records.Point createdPoint), Records.Context.Create(set, "P", out Records.Point generatedCreatedPoint));
        Same.State(createdPoint, generatedCreatedPoint);
    }

    [Fact]
    public void Nested_records_struct_groups_and_record_dictionaries_map_as_generated_code_maps_them()
    {
        var set = Set("""
            {"Body": {
              "Arm": {"Reach": {"$type": "number", "$value": 3}, "Joints": {"$type": "number", "$value": 2}, "Grip": {"$type": "number", "$value": 1}},
              "Center": {"X": {"$type": "number", "$value": 4}},
              "Fixed": {"X": {"$type": "number", "$value": 5}},
              "Legs": {"Left": {"Reach": {"$type": "number", "$value": 6}}, "Bad": {"$type": "number", "$value": 7}}
            }}
            """);

        Both(new Records.Body(), new Records.Body(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Records.Context.Populate(t, set, b), "Body");
        Same.Result(Reflection.Create(set, "Body", out Records.Body reflected), Records.Context.Create(set, "Body", out Records.Body generated));
        Same.State(reflected, generated);
    }

    // TokenMappingTests.A_binding_applies_only_the_members_a_reload_changed.
    [Fact]
    public void A_binding_applies_the_members_a_reload_changed_as_a_generated_binding_does()
    {
        var reflectedSet = Set("""{"Boss": {"Speed": {"$type": "number", "$value": 1}, "Health": {"$type": "number", "$value": 10}}}""");
        var generatedSet = Set("""{"Boss": {"Speed": {"$type": "number", "$value": 1}, "Health": {"$type": "number", "$value": 10}}}""");
        var reflectedBoss = new BindingModels.Boss();
        var generatedBoss = new BindingModels.Boss();

        using var reflected = Reflection.Bind(reflectedBoss, reflectedSet, "Boss");
        using var generated = BindingModels.Context.Bind(generatedBoss, generatedSet, "Boss");
        Same.Result(reflected.Initial, generated.Initial);
        reflectedBoss.SpeedSets.ShouldBe(1);

        foreach (var json in new[]
        {
            """{"Boss": {"Speed": {"$type": "number", "$value": 1}, "Health": {"$type": "number", "$value": 20}}}""",
            """{"Boss": {"Speed": {"$type": "number", "$value": "{Nope}"}, "Health": {"$type": "number", "$value": 20}}}""",
            """{"Boss": {"Speed": {"$type": "number", "$value": 4}}}""",
        })
        {
            reflectedSet.Reload(0, json);
            generatedSet.Reload(0, json);
            Same.Result(reflected.Last, generated.Last);
            Same.State(reflectedBoss, generatedBoss);
        }

        reflectedBoss.SpeedSets.ShouldBe(2);
        reflected.Dispose();
        reflectedSet.Reload(0, """{"Boss": {"Speed": {"$type": "number", "$value": 7}, "Health": {"$type": "number", "$value": 30}}}""");
        reflectedBoss.Speed.ShouldBe(4);
    }

    [Fact]
    public void Interleaved_fields_and_auto_properties_get_the_generated_ordinals()
    {
        var set = Set("""{"M0": {"$type": "number", "$value": 0}, "M2": {"$type": "number", "$value": 2.5}, "M5": {"$type": "number", "$value": 5}, "M7": {"$type": "number", "$value": "{M9}"}}""");

        var (reflected, _) = Both(new Many.Many(), new Many.Many(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Many.Context.Populate(t, set, b), string.Empty);

        reflected.AppliedMembers.ShouldBe(["Many.M0", "Many.M5"]);
        reflected.UnmatchedMembers.ShouldBe(["Many.M1", "Many.M3", "Many.M4", "Many.M6"]);
    }

    [Fact]
    public void The_snapshot_model_creates_and_populates_as_generated_code_does()
    {
        var set = Set("""{"Health": {"$type": "number", "$value": 12}, "Eye": {"Spread": {"$type": "number", "$value": 2}}}""");

        Both(new Snapshot.Model(), new Snapshot.Model(), (t, b) => Reflection.Populate(t, set, b), (t, b) => Snapshot.Context.Populate(t, set, b), string.Empty);
        Same.Result(Reflection.Create(set, string.Empty, out Snapshot.Model reflected), Snapshot.Context.Create(set, string.Empty, out Snapshot.Model generated));
        Same.State(reflected, generated);
    }

    // BossEnemyAnimationTests.A_boss_maps_from_a_layered_set_and_follows_a_reload, through both routes.
    [Fact]
    public void The_boss_maps_from_a_layered_set_and_follows_a_reload_as_a_generated_binding_does()
    {
        const string Base = """
            {
              "Shared": { "Gravity": { "$type": "number", "$value": 9.8 } },
              "Boss": {
                "$type": "number",
                "Speed": { "$value": 120 },
                "Health": { "$value": 300 },
                "OpeningPhase": { "$value": 1 },
                "WindUp": { "$type": "duration", "$value": { "value": 400, "unit": "ms" } },
                "ShadowOffset": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
                "Tint": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } },
                "Eye": { "Spread": { "$value": 1.5 }, "BlinkRate": { "$value": "{Boss.Speed}" } },
                "Limbs": {
                  "Left": { "Reach": { "$value": 2 }, "Joints": { "$value": 3 } },
                  "Right": { "Reach": { "$value": 2.5 }, "Joints": { "$value": 4 } }
                },
                "Taunt": { "$value": 7 }
              }
            }
            """;
        const string Hard = """
            {
              "Boss": {
                "Health": { "$type": "number", "$value": 600 },
                "WindUp": { "$type": "duration", "$value": { "value": 0.25, "unit": "s" } }
              }
            }
            """;
        var reflectedSet = Set(Base, Hard);
        var generatedSet = Set(Base, Hard);
        var reflectedBoss = new Boss.BossEnemyAnimation();
        var generatedBoss = new Boss.BossEnemyAnimation();

        using var reflected = Reflection.Bind(reflectedBoss, reflectedSet, "Boss");
        using var generated = Boss.GameTokenContext.Bind(generatedBoss, generatedSet, "Boss");

        Same.Result(reflected.Initial, generated.Initial);
        Same.State(reflectedBoss, generatedBoss);
        reflected.Initial.UnmatchedTokens.ShouldBe(["Boss.Taunt"]);
        reflectedBoss.WindUp.ShouldBe(TimeSpan.FromMilliseconds(250));

        var reload = Hard.Replace("0.25", "0.5").Replace(
            "\"Health\"", "\"Tint\": { \"$type\": \"color\", \"$value\": { \"colorSpace\": \"srgb\", \"components\": [0, 0, 1] } },\n    \"Health\"");
        reflectedSet.Reload(1, reload);
        generatedSet.Reload(1, reload);

        Same.Result(reflected.Last, generated.Last);
        Same.State(reflectedBoss, generatedBoss);
        reflected.Last.AppliedMembers.ShouldBe(["BossEnemyAnimation.WindUp", "BossEnemyAnimation.Tint"]);

        // The boss also writes as the generator writes it (it is a [TokenSerializable] type too).
        Reflection.ToDocument(reflectedBoss).ToString().ShouldBe(Boss.GameTokenContext.ToDocument(generatedBoss).ToString());
    }

    // TokenMappingTests.Create_sets_required_members_and_a_required_member_is_a_required_token: a C# required member is a
    // required token through both routes and gets its default when the token is missing; [SetsRequiredMembers] lets
    // Create keep what the constructor gave an ignored one.
    [Fact]
    public void Required_members_are_required_tokens_and_get_their_default_without_one_as_generated_code_gives_it()
    {
        var set = Set("""{"Speed": {"$type": "number", "$value": 3}}""");

        var reflectedCreate = Reflection.Create(set, string.Empty, out Required.Boss reflected);
        var generatedCreate = Required.Context.Create(set, string.Empty, out Required.Boss generated);
        Same.Result(reflectedCreate, generatedCreate);
        Same.State(reflected, generated);
        (reflected.Speed, reflected.Armor, reflected.Health).ShouldBe((3d, 0d, 10d));
        reflectedCreate.Errors.Select(e => (e.Kind, e.Member)).ShouldBe([(TokenMappingErrorKind.MissingRequired, "Boss.Armor")]);

        var (populated, _) = Both(new Required.Boss { Speed = 1, Armor = 2 }, new Required.Boss { Speed = 1, Armor = 2 }, (t, b) => Reflection.Populate(t, set, b), (t, b) => Required.Context.Populate(t, set, b), string.Empty);
        populated.AppliedMembers.ShouldBe(["Boss.Speed"]);
        populated.Errors.Select(e => e.Kind).ShouldBe([TokenMappingErrorKind.MissingRequired]);

        Same.Result(Reflection.Create(set, string.Empty, out Required.Seeded reflectedSeeded), Required.Context.Create(set, string.Empty, out Required.Seeded generatedSeeded));
        Same.State(reflectedSeeded, generatedSeeded);
        reflectedSeeded.Seed.ShouldBe(7);
    }

    // TokenMappingTests.A_required_member_that_is_a_constructor_parameter_takes_its_token_over_the_constructor: generated
    // code must also set the required member in the initializer, so its token wins over what the constructor made of it.
    [Fact]
    public void A_required_member_that_is_a_constructor_parameter_takes_its_token_as_generated_code_gives_it()
    {
        var set = Set("""{"X": {"$type": "number", "$value": 3}}""");

        var reflectedCreate = Reflection.Create(set, string.Empty, out Required.Doubled reflected);
        var generatedCreate = Required.Context.Create(set, string.Empty, out Required.Doubled generated);

        reflectedCreate.Errors.ShouldBeEmpty();
        Same.Result(reflectedCreate, generatedCreate);
        generated.X.ShouldBe(3);
        reflected.X.ShouldBe(3);
    }

    // TokenMappingTests.A_required_member_create_cannot_set_is_a_warning_unless_the_constructor_sets_required_members:
    // Populate works, Create throws naming the member.
    [Fact]
    public void A_required_member_create_cannot_set_populates_and_refuses_create()
    {
        var set = Set("""{"Speed": {"$type": "number", "$value": 2}}""");
        var target = new Unreadable.UnsetRequired { Seed = 1 };

        Reflection.Populate(target, set, string.Empty).AppliedMembers.ShouldBe(["UnsetRequired.Speed"]);
        target.Speed.ShouldBe(2);
        var error = Should.Throw<InvalidOperationException>(() => Reflection.Create(set, string.Empty, out Unreadable.UnsetRequired _));
        error.Message.ShouldContain("AMB0614:", Case.Sensitive);
        error.Message.ShouldContain("'Seed'", Case.Sensitive);
    }

    // TokenMappingTests.A_policy_name_another_member_reads_is_a_duplicate.
    [Fact]
    public void A_policy_name_another_member_reads_throws_the_duplicate_diagnostic()
    {
        var context = new TokenReflectionContext(TokenNamingPolicy.CamelCase, ignoreCase: false);

        var error = Should.Throw<InvalidOperationException>(() => context.Populate(new Unreadable.PolicyTwins(), Set("{}"), string.Empty));

        error.Message.ShouldContain("AMB0608:", Case.Sensitive);
        error.Message.ShouldContain("'Speed' and 'Other'", Case.Sensitive);
        error.Message.ShouldContain("both read 'speed'", Case.Sensitive);
    }

    // TokenMappingTests.Create_builds_a_struct_with_its_parameterless_constructor_never_a_parameterized_one.
    [Fact]
    public void A_struct_is_created_with_its_parameterless_constructor_as_generated_code_creates_it()
    {
        var set = Set("""{"Width": {"$type": "number", "$value": 3}, "Height": {"$type": "number", "$value": 4}}""");

        var reflectedCreate = Reflection.Create(set, string.Empty, out Records.Size reflected);

        Same.Result(reflectedCreate, Records.Context.Create(set, string.Empty, out Records.Size generated));
        Same.State(reflected, generated);
        reflected.ShouldBe(default(Records.Size));
        reflectedCreate.UnmatchedMembers.ShouldBe(["Size.Width", "Size.Height"]);
    }

    // TokenMappingTests.A_type_with_no_constructor_create_can_use_gets_populate_and_a_warning: Populate works, Create throws.
    [Fact]
    public void A_type_with_no_constructor_create_can_use_populates_and_refuses_create()
    {
        var set = Set("""{"Speed": {"$type": "number", "$value": 2}}""");

        Both(new NotCreatable.Model(1), new NotCreatable.Model(1), (t, b) => Reflection.Populate(t, set, b), (t, b) => NotCreatable.Context.Populate(t, set, b), string.Empty);
        Should.Throw<InvalidOperationException>(() => Reflection.Create(set, string.Empty, out NotCreatable.Model _)).Message.ShouldContain("AMB0610:", Case.Sensitive);
    }

    [Fact]
    public void Null_arguments_throw_as_the_generated_methods_do()
    {
        var set = Set("{}");
        var point = default(Records.Point);

        Should.Throw<ArgumentNullException>(() => Reflection.Populate<Snapshot.Model>(null!, set, string.Empty)).ParamName.ShouldBe("target");
        Should.Throw<ArgumentNullException>(() => Reflection.Populate(new Snapshot.Model(), null!, string.Empty)).ParamName.ShouldBe("set");
        Should.Throw<ArgumentNullException>(() => Reflection.Populate(new Snapshot.Model(), set, null!)).ParamName.ShouldBe("basePath");
        Should.Throw<ArgumentNullException>(() => Reflection.Populate(ref point, null!, string.Empty)).ParamName.ShouldBe("set");
        Should.Throw<ArgumentNullException>(() => Reflection.Create(set, null!, out Snapshot.Model _)).ParamName.ShouldBe("basePath");
        Should.Throw<ArgumentNullException>(() => Reflection.Bind<Snapshot.Model>(null!, set, string.Empty)).ParamName.ShouldBe("target");
    }

    // TokenMappingTests.A_member_the_rules_cannot_map_raises_its_diagnostic: the same IDs, as an exception.
    [Theory]
    [InlineData(typeof(Unreadable.ObjectMember), "AMB0601")]
    [InlineData(typeof(Unreadable.ListMember), "AMB0601")]
    [InlineData(typeof(Unreadable.BoolMember), "AMB0602")]
    [InlineData(typeof(Unreadable.StringMember), "AMB0602")]
    [InlineData(typeof(Unreadable.BadConverter), "AMB0603")]
    [InlineData(typeof(Unreadable.SelfMember), "AMB0604")]
    [InlineData(typeof(Unreadable.DottedName), "AMB0606")]
    [InlineData(typeof(Unreadable.EmptyPathName), "AMB0606")]
    [InlineData(typeof(Unreadable.IgnoredAndRequired), "AMB0607")]
    [InlineData(typeof(Unreadable.NameAndPath), "AMB0607")]
    [InlineData(typeof(Unreadable.TwinNames), "AMB0608")]
    [InlineData(typeof(Unreadable.Mistyped), "AMB0609")]
    [InlineData(typeof(Unreadable.MistypedConverter), "AMB0609")]
    public void A_type_the_rules_cannot_map_throws_naming_the_generator_diagnostic(Type type, string id)
    {
        var error = Should.Throw<InvalidOperationException>(() => Generic.Call(Reflection, nameof(TokenReflectionContext.Populate), type, Activator.CreateInstance(type), Set("{}"), string.Empty));

        error.Message.ShouldContain(id + ":", Case.Sensitive);
        error.Message.Split(["AMB0"], StringSplitOptions.None).Length.ShouldBe(2, error.Message);
    }

    private static TokenSet Set(params string[] layers)
    {
        var set = new TokenSet();
        foreach (var layer in layers)
        {
            set.AddLayer(TokenDocument.Load(layer));
        }

        return set;
    }

    // Populates one target through each route and asserts the same result and the same state.
    private static (TokenMappingResult Reflected, TokenMappingResult Generated) Both<T>(
        T reflectedTarget, T generatedTarget, Func<T, string, TokenMappingResult> reflect, Func<T, string, TokenMappingResult> generate, string basePath)
    {
        var reflected = reflect(reflectedTarget, basePath);
        var generated = generate(generatedTarget, basePath);
        Same.Result(reflected, generated);
        Same.State(reflectedTarget, generatedTarget);
        return (reflected, generated);
    }
}

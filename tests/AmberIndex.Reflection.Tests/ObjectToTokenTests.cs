using System;
using AmberIndex.Mapping;
using AmberIndex.Reflection.Tests.Support;
using Shouldly;
using Xunit;
using Golden = AmberIndex.Reflection.Tests.Models.Golden;
using Naming = AmberIndex.Reflection.Tests.Models.Naming;
using Order = AmberIndex.Reflection.Tests.Models.Order;
using Overrides = AmberIndex.Reflection.Tests.Models.Overrides;
using Small = AmberIndex.Reflection.Tests.Models.Small;
using Unmappable = AmberIndex.Reflection.Tests.Models.Unmappable;

namespace AmberIndex.Reflection.Tests;

/// <summary>
/// Phase 20, F20.1 (T20.1.1, T20.1.2): the reflection route writes every Phase 05 generator test type byte for byte as
/// the generated writer does, updates a document with the same edits, and refuses a type the generator would not compile,
/// naming the generator's diagnostic.
/// </summary>
public sealed class ObjectToTokenTests
{
    // ObjectTokensTests.Expected: the generator's golden document for a new BossEnemyAnimation.
    private const string Expected = """
        {
          "Speed": {
            "$type": "number",
            "$value": 120,
            "$description": "Units per second"
          },
          "Health": {
            "$type": "number",
            "$value": 300
          },
          "Mood": {
            "$type": "number",
            "$value": 5
          },
          "Blink": {
            "$type": "duration",
            "$value": {"value": 250, "unit": "ms"}
          },
          "Tint": {
            "$type": "color",
            "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}
          },
          "Font": {
            "$type": "fontFamily",
            "$value": "Inter"
          },
          "OldSpeed": {
            "$type": "number",
            "$value": 100,
            "$deprecated": "Use Speed"
          },
          "Eye": {
            "Spread": {
              "$type": "number",
              "$value": 1.5
            }
          },
          "Phases": {
            "Intro": {
              "$type": "number",
              "$value": 1
            },
            "Rage": {
              "$type": "number",
              "$value": 2
            }
          },
          "Size": {
            "$type": "dimension",
            "$value": {"value": 16, "unit": "px"}
          }
        }

        """;

    private static readonly TokenReflectionContext Reflection = new();

    [Fact]
    public void The_golden_boss_is_written_byte_for_byte_as_the_generator_writes_it()
    {
        var boss = new Golden.BossEnemyAnimation();

        var reflected = Reflection.ToDocument(boss).ToString();

        reflected.ShouldBe(Golden.GameTokenContext.ToDocument(boss).ToString());
        reflected.ShouldBe(Expected.Replace("\r\n", "\n"));
    }

    [Fact]
    public void Set_nullables_groups_and_dictionaries_are_written_as_the_generator_writes_them()
    {
        var boss = new Golden.BossEnemyAnimation { Unset = 2.25f, NoEye = new Golden.Eye { SpreadRight = 3 }, OldSpeed = null, Font = null! };
        boss.Phases.Clear();
        boss.Phases["Late"] = -0.5;

        Reflection.ToDocument(boss).ToString().ShouldBe(Golden.GameTokenContext.ToDocument(boss).ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_small_model_is_written_as_the_generator_writes_it(bool filled)
    {
        var model = filled ? new Small.Model { Speed = 7, Old = 0.1f, Eye = new Small.Eye { Spread = 4 } } : new Small.Model();

        Reflection.ToDocument(model).ToString().ShouldBe(Small.Context.ToDocument(model).ToString());
    }

    // ObjectTokensTests.A_float_is_written_as_its_shortest_text.
    [Fact]
    public void A_float_is_written_as_its_shortest_text_as_the_generator_writes_it()
    {
        var model = new Small.Model { Old = 0.1f };

        var reflected = Reflection.ToDocument(model).ToString();

        reflected.ShouldBe(Small.Context.ToDocument(model).ToString());
        reflected.ShouldContain("\"$value\": 0.1\n", Case.Sensitive);
    }

    // ObjectTokensTests.An_overridden_property_is_one_member.
    [Fact]
    public void An_overridden_property_is_one_member_as_the_generator_writes_it()
    {
        var model = new Overrides.Model();

        var reflected = Reflection.ToDocument(model).ToString();

        reflected.ShouldBe(Overrides.Context.ToDocument(model).ToString());
        reflected.ShouldContain("\"$value\": 2\n", Case.Sensitive);
    }

    // An override of one accessor keeps the other from the base, so the member is still written.
    [Fact]
    public void An_override_of_the_setter_alone_is_still_written_as_the_generator_writes_it()
    {
        var model = new Overrides.SetterOnly();

        var reflected = Reflection.ToDocument(model).ToString();

        reflected.ShouldBe(Overrides.Context.ToDocument(model).ToString());
        reflected.ShouldContain("\"Speed\": {", Case.Sensitive);
    }

#if NET // Covariant return types need .NET 5 or later.
    [Fact]
    public void A_covariant_override_is_one_member_of_the_derived_type_as_the_generator_writes_it()
    {
        var model = new Overrides.Covariant();

        var reflected = Reflection.ToDocument(model).ToString();

        reflected.ShouldBe(Overrides.Context.ToDocument(model).ToString());
        reflected.ShouldContain("\"Tail\": {", Case.Sensitive);
    }
#endif

    [Fact]
    public void Integers_keep_every_digit_as_the_generator_writes_them()
    {
        var model = new Overrides.Digits();

        var reflected = Reflection.ToDocument(model).ToString();

        reflected.ShouldBe(Overrides.Context.ToDocument(model).ToString());
        reflected.ShouldContain("\"$value\": 9007199254740993\n", Case.Sensitive);
        reflected.ShouldContain("\"$value\": 18446744073709551615\n", Case.Sensitive);
    }

    [Fact]
    public void A_naming_policy_from_the_context_renames_members_but_not_given_names()
    {
        var model = new Naming.Model();

        var reflected = TokenReflectionContext.FromAttributes(typeof(Naming.Context)).ToDocument(model).ToString();

        reflected.ShouldBe(Naming.Context.ToDocument(model).ToString());
        reflected.ShouldContain("\"jump-height\"", Case.Sensitive);
        reflected.ShouldContain("\"UIScale\"", Case.Sensitive);
    }

    [Fact]
    public void Inherited_members_fields_and_auto_properties_keep_declaration_order()
    {
        var model = new Order.Mixed();

        Reflection.ToDocument(model).ToString().ShouldBe(Order.Context.ToDocument(model).ToString());
    }

    // The documented limit (TokenReflectionContext remarks): a property with no backing field cannot be placed against a
    // public field declared after it, so it goes just before the next auto property.
    [Fact]
    public void A_computed_property_before_a_public_field_is_written_just_before_the_next_auto_property()
    {
        var model = new Order.Model();

        var reflected = TokenDocument.Load(Reflection.ToDocument(model).ToString());
        var generated = TokenDocument.Load(Order.Context.ToDocument(model).ToString());

        Names(reflected).ShouldBe(["Field", "Computed", "Auto"]);
        Names(generated).ShouldBe(["Computed", "Field", "Auto"]);
    }

    // ObjectTokensTests.The_generated_update_changes_only_what_differs, through both routes on the same input.
    [Fact]
    public void An_update_makes_the_edits_the_generated_update_makes()
    {
        var model = new Golden.BossEnemyAnimation();
        var text = Golden.GameTokenContext.ToDocument(model).ToString()
            .Replace("\"$value\": 120,", "\"$value\": 120, // tuned")
            .Replace("  \"Health\": {\n    \"$type\": \"number\",\n    \"$value\": 300\n  },\n", string.Empty);
        var reflectedDocument = TokenDocument.Load(text);
        var generatedDocument = TokenDocument.Load(text);
        model.Speed = 140;

        var reflected = Reflection.Update(reflectedDocument, model);
        var generated = Golden.GameTokenContext.Update(generatedDocument, model);

        reflected.Applied.ShouldBeTrue(reflected.Error?.Message);
        reflected.Changed.ShouldBe(generated.Changed);
        reflected.Added.ShouldBe(generated.Added);
        reflected.Removed.ShouldBe(generated.Removed);
        reflected.Changed.ShouldBe(["Speed"]);
        reflectedDocument.ToString().ShouldBe(generatedDocument.ToString());
        reflectedDocument.ToString().ShouldContain("\"$value\": 140, // tuned", Case.Sensitive);
    }

    [Fact]
    public void An_update_with_options_deletes_what_the_generated_update_deletes()
    {
        var model = new Small.Model { Speed = 1 };
        const string Text = "{\n  \"Speed\": {\"$type\": \"number\", \"$value\": 2},\n  \"Gone\": {\"$type\": \"number\", \"$value\": 3}\n}\n";
        var options = new TokenUpdateOptions { DeleteMissing = true };
        var reflectedDocument = TokenDocument.Load(Text);
        var generatedDocument = TokenDocument.Load(Text);

        var reflected = Reflection.Update(reflectedDocument, model, options);
        var generated = Small.Context.Update(generatedDocument, model, options);

        reflected.Removed.ShouldBe(generated.Removed);
        reflected.Removed.ShouldBe(["Gone"]);
        reflectedDocument.ToString().ShouldBe(generatedDocument.ToString());
    }

    [Fact]
    public void Null_arguments_throw_as_the_generated_methods_do()
    {
        Should.Throw<ArgumentNullException>(() => Reflection.ToDocument<Small.Model>(null!)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => Reflection.Update(null!, new Small.Model())).ParamName.ShouldBe("document");
        Should.Throw<ArgumentNullException>(() => Reflection.Update<Small.Model>(TokenDocument.Load("{}"), null!)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => TokenReflectionContext.FromAttributes(null!)).ParamName.ShouldBe("contextType");
    }

    // A value the builder refuses (a NaN number, a dictionary key DTCG forbids) throws as it does from generated code.
    [Fact]
    public void A_value_the_builder_refuses_throws_as_from_the_generated_writer()
    {
        var model = new Golden.BossEnemyAnimation { Speed = double.NaN };
        var withKey = new Golden.BossEnemyAnimation();
        withKey.Phases["{x}"] = 1;

        Should.Throw<ArgumentException>(() => Reflection.ToDocument(model)).Message
            .ShouldBe(Should.Throw<ArgumentException>(() => Golden.GameTokenContext.ToDocument(model)).Message);
        Should.Throw<ArgumentException>(() => Reflection.ToDocument(withKey)).Message
            .ShouldBe(Should.Throw<ArgumentException>(() => Golden.GameTokenContext.ToDocument(withKey)).Message);
    }

    // ObjectTokensTests.A_member_the_rules_cannot_map_raises_its_diagnostic: the same IDs, as an exception.
    [Theory]
    [InlineData(typeof(Unmappable.ObjectMember), "AMB0501")]
    [InlineData(typeof(Unmappable.ListMember), "AMB0501")]
    [InlineData(typeof(Unmappable.BoolMember), "AMB0502")]
    [InlineData(typeof(Unmappable.StringMember), "AMB0502")]
    [InlineData(typeof(Unmappable.BadConverter), "AMB0503")]
    [InlineData(typeof(Unmappable.SelfMember), "AMB0504")]
    [InlineData(typeof(Unmappable.DottedName), "AMB0506")]
    [InlineData(typeof(Unmappable.DollarName), "AMB0506")]
    [InlineData(typeof(Unmappable.TwinNames), "AMB0507")]
    [InlineData(typeof(Unmappable.Mistyped), "AMB0508")]
    [InlineData(typeof(Unmappable.MistypedConverter), "AMB0508")]
    public void A_type_the_rules_cannot_map_throws_naming_the_generator_diagnostic(Type type, string id)
    {
        var error = Should.Throw<InvalidOperationException>(() => Generic.Call(Reflection, nameof(TokenReflectionContext.ToDocument), type, Activator.CreateInstance(type)));

        error.Message.ShouldContain(id + ":", Case.Sensitive);
        error.Message.Split(["AMB0"], StringSplitOptions.None).Length.ShouldBe(2, error.Message);
    }

    private static string[] Names(TokenDocument document)
    {
        var set = new TokenSet();
        set.AddLayer(document);
        return [.. set.Scope(string.Empty).GetNames()];
    }
}

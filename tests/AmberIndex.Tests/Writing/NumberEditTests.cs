using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Value edits on <c>number</c> tokens (F03.2, F03.3; design "Value edits replace only the value's text at its
/// position", "Edits are atomic per call"): each before/after pair under <c>Fixtures/Edits/</c> is compared byte for
/// byte, the change is confined to the token's <c>$value</c> text, and every refused edit leaves the bytes, tree, error
/// list and version unchanged. Number text follows D-08 (shortest round-trip, ECMAScript layout, identical on every
/// target).
/// </summary>
public sealed class NumberEditTests
{
    private static readonly Dictionary<string, (string Path, string Text, Func<TokenDocument, TokenEditResult> Edit)> Pairs = new(StringComparer.Ordinal)
    {
        ["set-int"] = ("Enemy.Speed", "140", d => d.SetValue("Enemy.Speed", 140)),
        ["set-double"] = ("Enemy.Spread", "0.35", d => d.SetValue("Enemy.Spread", 0.35)),
        ["set-float"] = ("Enemy.Spread", "0.1", d => d.SetValue("Enemy.Spread", 0.1f)),
        ["set-long"] = ("Enemy.Speed", "9007199254740993", d => d.SetValue("Enemy.Speed", 9007199254740993L)),
        ["set-double-exponent"] = ("Enemy.Spread", "1e+21", d => d.SetValue("Enemy.Spread", 1e21)),
        ["set-crlf-bom"] = ("water.submersion", "0.5", d => d.SetValue("water.submersion", 0.5)),
        ["set-cr-only"] = ("zIndex.modal", "150", d => d.SetValue("zIndex.modal", 150)),
        ["set-mixed-endings"] = ("opacity.faint", "0.25", d => d.SetValue("opacity.faint", 0.25)),
        ["set-over-alias"] = ("spacing.gap", "8", d => d.SetValue("spacing.gap", 8)),
        ["set-commented"] = ("Enemy.Speed", "95.5", d => d.SetValue("Enemy.Speed", 95.5)),
        ["set-root-token"] = ("accent.$root", "-2.5", d => d.SetValue("accent.$root", -2.5)),
    };

    public static TheoryData<string> PairNames { get; } = new(Pairs.Keys);

    [Theory]
    [MemberData(nameof(PairNames))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string name)
    {
        var before = Fixture.ReadBytes("Edits/" + name + ".before.tokens.json");
        var after = Fixture.ReadBytes("Edits/" + name + ".after.tokens.json");
        var (path, text, edit) = Pairs[name];

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(before, new TokenLoadOptions { Strict = strict });
            var valueSpan = document.FindNode(path)!.ValueMember!.ValueSpan;

            var result = edit(document);

            result.Applied.ShouldBeTrue();
            result.Error.ShouldBeNull();
            document.Version.ShouldBe(1);
            var edited = document.ToUtf8Bytes();
            edited.ShouldBe(after, $"Strict = {strict}");
            EditAssert.ConfinedTo(before, edited, valueSpan.Start, valueSpan.Length, Bytes.Utf8(text));

            // The edited document is the document the after file loads as: same tree spans, same findings at the same positions.
            TreeSpans.Check(document);
            var reloaded = TokenDocument.Load(after, new TokenLoadOptions { Strict = strict });
            Describe(document.Errors).ShouldBe(Describe(reloaded.Errors));
            document.FindNode(path)!.RawValue!.Value.GetRawText().ShouldBe(reloaded.FindNode(path)!.RawValue!.Value.GetRawText());
        }
    }

    [Fact]
    public void Spec_example_SetValue_EnemySpeed_140_replaces_only_120()
    {
        var before = Fixture.ReadBytes("Edits/set-int.before.tokens.json");
        var document = TokenDocument.Load(before);
        var start = IndexOf(before, "120");

        document.SetValue("Enemy.Speed", 140).Applied.ShouldBeTrue();

        EditAssert.ConfinedTo(before, document.ToUtf8Bytes(), start, 3, Bytes.Utf8("140"));
    }

    [Fact]
    public void Successive_edits_increment_the_version_and_each_keeps_the_rest_of_the_file()
    {
        var before = Fixture.ReadBytes("Edits/set-int.before.tokens.json");
        var document = TokenDocument.Load(before);
        document.Version.ShouldBe(0);

        document.SetValue("Enemy.Speed", 140).Applied.ShouldBeTrue();
        document.Version.ShouldBe(1);
        document.SetValue("Enemy.Spread", 0.35).Applied.ShouldBeTrue();
        document.Version.ShouldBe(2);
        document.SetValue("Enemy.Speed", 1234567).Applied.ShouldBeTrue();
        document.Version.ShouldBe(3);

        var expected = Bytes.Utf8(Text(before).Replace("120", "1234567").Replace("1.50", "0.35"));
        document.ToUtf8Bytes().ShouldBe(expected);
        TreeSpans.Check(document);
    }

    [Fact]
    public void Edited_value_is_saved_by_every_output()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-crlf-bom.before.tokens.json"));
        var after = Fixture.ReadBytes("Edits/set-crlf-bom.after.tokens.json");

        document.SetValue("water.submersion", 0.5).Applied.ShouldBeTrue();

        using var destination = new System.IO.MemoryStream();
        document.Save(destination);
        destination.ToArray().ShouldBe(after);
        document.ToString().ShouldBe(Text(after));
    }

    [Fact]
    public void Raw_value_read_before_an_edit_keeps_its_bytes()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        var speed = document.FindNode("Enemy.Speed")!.RawValue!.Value;

        document.SetValue("Enemy.Speed", 140).Applied.ShouldBeTrue();

        speed.GetRawText().ShouldBe("120");
        document.FindNode("Enemy.Speed")!.RawValue!.Value.GetRawText().ShouldBe("140");
    }

    [Theory]
    [InlineData("Enemy.Spread", 1.5)]
    [InlineData("Enemy.Speed", 120.0)]
    public void Setting_the_current_value_changes_nothing(string path, double value)
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        var bytes = document.ToUtf8Bytes();
        var root = document.Root;
        var errors = document.Errors;

        var result = document.SetValue(path, value);

        result.Applied.ShouldBeTrue();
        document.ToUtf8Bytes().ShouldBe(bytes, "1.50 stays 1.50: the value is unchanged, so the text is not touched");
        document.Version.ShouldBe(0);
        document.Root.ShouldBeSameAs(root);
        document.Errors.ShouldBeSameAs(errors);
    }

    [Fact]
    public void Setting_the_current_value_through_each_overload_changes_nothing()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("numbers-unusual.tokens.json"));
        var bytes = document.ToUtf8Bytes();

        document.SetValue("n.e3", 1000).Applied.ShouldBeTrue();
        document.SetValue("n.zeroPointZero", 0).Applied.ShouldBeTrue();
        document.SetValue("n.zeroPointZero", -0.0).Applied.ShouldBeTrue();
        document.SetValue("n.E3", 1000L).Applied.ShouldBeTrue();
        document.SetValue("n.onePointFifty", 1.5f).Applied.ShouldBeTrue();
        document.SetValue("n.small", 1e-7).Applied.ShouldBeTrue();

        document.ToUtf8Bytes().ShouldBe(bytes);
        document.Version.ShouldBe(0);
    }

    [Theory]
    [InlineData("0.1", "0.1", 0)]
    [InlineData("0.1000000001", "0.1", 1)]
    [InlineData("0.10000000149011612", "0.1", 1)]
    public void Float_overload_is_unchanged_only_when_the_new_text_reads_as_the_old_double(string old, string expected, int version)
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": " + old + "}}");

        document.SetValue("a", 0.1f).Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": " + expected + "}}");
        document.Version.ShouldBe(version);
    }

    [Fact]
    public void Negative_zero_is_not_the_same_value_as_zero()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": -0}, \"b\": {\"$type\": \"number\", \"$value\": -0}}");

        document.SetValue("a", 0.0).Applied.ShouldBeTrue();
        document.SetValue("b", 0).Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 0}, \"b\": {\"$type\": \"number\", \"$value\": 0}}");
        document.Version.ShouldBe(2);
    }

    [Theory]
    [InlineData("9007199254740992", 9007199254740993L, "9007199254740993", 1)]
    [InlineData("9007199254740993", 9007199254740993L, "9007199254740993", 0)]
    [InlineData("-9223372036854775807", long.MinValue, "-9223372036854775808", 1)]
    [InlineData("9.007199254740992e15", 9007199254740992L, "9.007199254740992e15", 0)]
    public void Integer_overloads_compare_integer_text_digit_for_digit(string old, long value, string expected, int version)
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": " + old + "}}");

        document.SetValue("a", value).Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": " + expected + "}}");
        document.Version.ShouldBe(version);
    }

    // Every integer type writes its exact digits: a ulong needs its own overload (it would otherwise bind float and write
    // 123456790), and the smaller types bind int or long.
    [Fact]
    public void Every_integer_type_writes_its_exact_digits()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 0}}");
        string Set(Func<TokenDocument, TokenEditResult> edit)
        {
            edit(document).Applied.ShouldBeTrue();
            return document.ToString();
        }

        Set(d => d.SetValue("a", 123456789UL)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 123456789}}");
        Set(d => d.SetValue("a", ulong.MaxValue)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 18446744073709551615}}");
        Set(d => d.SetValue("a", uint.MaxValue)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 4294967295}}");
        Set(d => d.SetValue("a", long.MaxValue)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 9223372036854775807}}");
        Set(d => d.SetValue("a", short.MinValue)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": -32768}}");
        Set(d => d.SetValue("a", byte.MaxValue)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 255}}");
        Set(d => d.SetValue("a", 16777217)).ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 16777217}}");
    }

    [Fact]
    public void Float_overload_writes_float_shortest_digits()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 0}}");

        document.SetValue("a", 0.1f).Applied.ShouldBeTrue();
        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 0.1}}");
        document.SetValue("a", 16777217f).Applied.ShouldBeTrue();
        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": 16777216}}");
    }

    [Theory]
    [InlineData(-0.0, "0")]
    [InlineData(1e-7, "1e-7")]
    [InlineData(0.000001, "0.000001")]
    [InlineData(123e20, "1.23e+22")]
    [InlineData(5e-324, "5e-324")]
    [InlineData(-1.7976931348623157e308, "-1.7976931348623157e+308")]
    public void Double_overload_writes_D08_text(double value, string expected)
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": \"{b}\"}}");

        document.SetValue("a", value).Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": " + expected + "}}");
    }

    [Theory]
    [InlineData(int.MinValue, "-2147483648")]
    [InlineData(int.MaxValue, "2147483647")]
    public void Int_overload_writes_plain_digits(int value, string expected)
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1.5}}");

        document.SetValue("a", value).Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": " + expected + "}}");
    }

    [Theory]
    [InlineData(long.MinValue, "-9223372036854775808")]
    [InlineData(long.MaxValue, "9223372036854775807")]
    public void Long_overload_writes_plain_digits(long value, string expected)
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1.5}}");

        document.SetValue("a", value).Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"a\": {\"$type\": \"number\", \"$value\": " + expected + "}}");
    }

    [Theory]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 1}}}", "g.t")]
    [InlineData("{\"g\": {\"$type\": \"color\", \"h\": {\"$type\": \"number\", \"t\": {\"$value\": 1}}}}", "g.h.t")]
    [InlineData("{\"g\": {\"$type\": \"color\", \"t\": {\"$type\": \"number\", \"$value\": 1}}}", "g.t")]
    [InlineData("{\"$type\": \"number\", \"t\": {\"$value\": 1}}", "t")]
    public void The_nearest_type_on_the_token_or_its_groups_decides(string json, string path)
    {
        var document = TokenDocument.Load(json);

        document.SetValue(path, 2).Applied.ShouldBeTrue();

        document.ToString().ShouldBe(json.Replace("\"$value\": 1", "\"$value\": 2"));
    }

    [Theory]
    [InlineData("Enemy.Missing")]
    [InlineData("Missing.Speed")]
    [InlineData("Enemy.Speed.$value")]
    [InlineData("Enemy.Speed.Child")]
    [InlineData("enemy.speed")]
    [InlineData("")]
    [InlineData("Enemy")]
    [InlineData("Enemy..Speed")]
    [InlineData(".Enemy.Speed")]
    [InlineData("Enemy.Speed.")]
    public void Unknown_empty_malformed_or_group_path_is_refused(string path)
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));

        var error = EditAssert.Refused(document, d => d.SetValue(path, 1), TokenErrorKind.PathNotFound);

        error.Path.ShouldBe(path);
        (error.Line, error.Column).ShouldBe((0, 0));
        error.Message.ShouldContain(path, Case.Sensitive);
    }

    [Theory]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}}", "c")]
    [InlineData("{\"f\": {\"$type\": \"boolean\", \"$value\": true}}", "f")]
    [InlineData("{\"s\": {\"$type\": \"string\", \"$value\": \"x\"}}", "s")]
    [InlineData("{\"v\": {\"$type\": \"vendor.thing\", \"$value\": 1}}", "v")]
    [InlineData("{\"g\": {\"$type\": \"dimension\", \"t\": {\"$value\": \"{x}\"}}}", "g.t")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$type\": \"duration\", \"$value\": 1}}}", "g.t")]
    [InlineData("{\"g\": {\"$type\": \"Number\", \"t\": {\"$value\": 1}}}", "g.t")]
    [InlineData("{\"c\":{\"$type\":\"color\",\"$value\":{\"colorSpace\":\"srgb\",\"components\":[1,0,0]}},\"g\":{\"$type\":\"number\",\"t\":{\"$value\":\"{c}\"}}}", "g.t")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"m\": {\"$value\": \"{c}\"}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{m}\"}}}", "g.t")]
    [InlineData("{\"cs\": {\"$type\": \"color\", \"x\": {\"$value\": {}}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{cs.x}\"}}}", "g.t")]
    [InlineData("{\"a\": {\"$type\": \"color\", \"$root\": {\"$value\": {}}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{a.$root}\"}}}", "g.t")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": {\"$ref\": \"#/c\"}}}}", "g.t")]
    public void A_number_on_a_token_of_another_type_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        var error = EditAssert.Refused(document, d => d.SetValue(path, 1), TokenErrorKind.TypeMismatch);

        error.Path.ShouldBe(path);
    }

    [Fact]
    public void Type_mismatch_is_reported_at_the_value()
    {
        const string Json = "{\"c\": {\"$type\": \"color\",\n  \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}}";
        var document = TokenDocument.Load(Json);

        var error = EditAssert.Refused(document, d => d.SetValue("c", 1.5), TokenErrorKind.TypeMismatch);

        (error.Line, error.Column).ShouldBe((2, Json.IndexOf("{\"colorSpace", StringComparison.Ordinal) - Json.IndexOf('\n') ));
        error.Message.ShouldContain("number", Case.Sensitive);
        error.Message.ShouldNotContain("srgb", Case.Sensitive);
    }

    [Fact]
    public void A_number_on_a_ref_token_is_refused()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$type\": \"number\", \"$ref\": \"#/a/$value\"}}");

        EditAssert.Refused(document, d => d.SetValue("r", 2), TokenErrorKind.TypeMismatch).Path.ShouldBe("r");
    }

    [Theory]
    [InlineData("{\"t\": {\"$value\": 1}}", "t")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$value\": \"{a}\"}}", "t")]
    [InlineData("{\"g\": {\"h\": {\"t\": {\"$value\": 1}}}}", "g.h.t")]
    [InlineData("{\"g\": {\"$type\": 5, \"t\": {\"$value\": 1}}}", "g.t")]
    public void A_token_with_no_type_after_the_edit_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetValue(path, 2), TokenErrorKind.MissingType).Path.ShouldBe(path);
    }

    [Theory]
    [InlineData("{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"m\": {\"$value\": \"{n}\"}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{m}\"}}}")]
    [InlineData("{\"ns\": {\"$type\": \"number\", \"x\": {\"$value\": 1}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{ns.x}\"}}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{g.x\"}}}")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{g..x}\"}}}")]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$ref\": \"#/a/$value\"}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{r}\"}}}")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{g.r}\"}, \"r\": {\"$ref\": \"#/c/$value/components/0\"}}}")]
    [InlineData("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\", \"q\": {\"$value\": 1}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{ext.q}\"}}}")]
    public void A_number_is_applied_when_the_alias_it_replaces_resolves_to_number_or_is_not_an_alias(string json)
    {
        var document = TokenDocument.Load(json);

        document.SetValue("g.t", 2).Applied.ShouldBeTrue();

        document.FindNode("g.t")!.RawValue!.Value.GetRawText().ShouldBe("2");
    }

    // The token's current type is its reference target's (spec 5.2.2). When the reference gives none, the edit is refused
    // with the kind of the error the chain stops at: a cycle, a missing target, a group. A $ref token's pointer target
    // types it before its group does (matrix A05).
    [Theory]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{g.t}\"}}}", TokenErrorKind.CircularAlias)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{g.u}\"}, \"u\": {\"$value\": \"{g.t}\"}}}", TokenErrorKind.CircularAlias)]
    [InlineData("{\"m\": {\"$value\": \"{n}\"}, \"n\": {\"$value\": \"{m}\"}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{m}\"}}}", TokenErrorKind.CircularAlias)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{nowhere}\"}}}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("{\"m\": {\"$value\": \"{nowhere}\"}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{m}\"}}}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("{\"grp\": {\"$type\": \"number\", \"x\": {\"$value\": 1}}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{grp}\"}}}", TokenErrorKind.AliasToGroup)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{g.r}\"}, \"r\": {\"$ref\": \"#/c/$value\"}}, \"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}}", TokenErrorKind.TypeMismatch)]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{h.r}\"}}, \"h\": {\"$type\": \"number\", \"r\": {\"$ref\": \"#/c/$value\"}}, \"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}}", TokenErrorKind.TypeMismatch)]
    public void A_number_is_refused_when_the_alias_it_replaces_gives_no_type(string json, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(json);

        var error = EditAssert.Refused(document, d => d.SetValue("g.t", 2), kind);

        error.Path.ShouldBe("g.t");
        error.Message.ShouldContain("'g.t'", Case.Sensitive);
    }

    // The alias target takes its group's $type through $extends (spec 6.4.2, 6.7.3; matrix A12).
    [Fact]
    public void A_number_is_refused_when_the_alias_target_is_typed_through_extends_as_another_type()
    {
        var document = TokenDocument.Load(
            "{\"$type\": \"number\", \"base\": {\"$type\": \"color\", \"p\": {\"$value\": {}}}, \"ext\": {\"$extends\": \"{base}\", \"q\": {\"$value\": 1}}, \"g\": {\"t\": {\"$value\": \"{ext.q}\"}}}");

        EditAssert.Refused(document, d => d.SetValue("g.t", 2), TokenErrorKind.TypeMismatch).Path.ShouldBe("g.t");
    }

    // A chain that is broken further on still gives the token a type when a token on it has its own $type.
    [Fact]
    public void A_number_is_applied_when_the_alias_names_a_number_token_whose_own_alias_is_broken()
    {
        var document = TokenDocument.Load("{\"m\": {\"$type\": \"number\", \"$value\": \"{nowhere}\"}, \"g\": {\"$type\": \"number\", \"t\": {\"$value\": \"{m}\"}}}");

        document.SetValue("g.t", 2).Applied.ShouldBeTrue();
    }

    // The extending group takes $type from its target (spec 6.4.2, 6.7.3; matrix A12), before the groups above it.
    [Fact]
    public void A_token_whose_type_comes_through_extends_takes_the_inherited_type()
    {
        var document = TokenDocument.Load(
            "{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"$type\": \"color\", \"ext\": {\"$extends\": \"{base}\", \"q\": {\"$value\": 2}}}");

        document.SetValue("ext.q", 3).Applied.ShouldBeTrue();
        document.FindNode("ext.q")!.RawValue!.Value.GetRawText().ShouldBe("3");
    }

    [Theory]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 1}, \"t\": {\"$value\": 2}}}", "g.t")]
    [InlineData("{\"g\": {\"$type\": \"number\", \"t\": {\"$value\": 1, \"$value\": 2}}}", "g.t")]
    public void An_edit_to_a_duplicated_path_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetValue(path, 3), TokenErrorKind.DuplicateKey).Path.ShouldBe(path);
    }

    [Fact]
    public void An_edit_under_a_duplicated_group_is_refused()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("duplicate-keys.tokens.json"));

        EditAssert.Refused(document, d => d.SetValue("speed.crawl", 1), TokenErrorKind.DuplicateKey).Path.ShouldBe("speed.crawl");
    }

    [Fact]
    public void NaN_and_infinities_are_refused()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));

        EditAssert.Refused(document, d => d.SetValue("Enemy.Speed", double.NaN), TokenErrorKind.NumberOutOfRange).Path.ShouldBe("Enemy.Speed");
        EditAssert.Refused(document, d => d.SetValue("Enemy.Speed", double.PositiveInfinity), TokenErrorKind.NumberOutOfRange);
        EditAssert.Refused(document, d => d.SetValue("Enemy.Speed", double.NegativeInfinity), TokenErrorKind.NumberOutOfRange);
        EditAssert.Refused(document, d => d.SetValue("Enemy.Speed", float.NaN), TokenErrorKind.NumberOutOfRange);
        EditAssert.Refused(document, d => d.SetValue("Enemy.Speed", float.PositiveInfinity), TokenErrorKind.NumberOutOfRange);
    }

    [Fact]
    public void A_document_that_cannot_be_read_refuses_edits_with_its_load_error()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1}");

        var error = EditAssert.Refused(document, d => d.SetValue("a", 2), TokenErrorKind.MalformedJson);

        error.ShouldBeSameAs(document.Errors[0]);
    }

    [Fact]
    public void A_refused_edit_after_an_applied_one_keeps_the_applied_state()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        document.SetValue("Enemy.Speed", 140).Applied.ShouldBeTrue();

        EditAssert.Refused(document, d => d.SetValue("Enemy.Speed", double.NaN), TokenErrorKind.NumberOutOfRange);

        document.Version.ShouldBe(1);
        document.ToUtf8Bytes().ShouldBe(Fixture.ReadBytes("Edits/set-int.after.tokens.json"));
    }

    [Fact]
    public void Null_path_throws_ArgumentNullException_from_every_overload()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.SetValue(null!, 1.0)).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.SetValue(null!, 1f)).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.SetValue(null!, 1)).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.SetValue(null!, 1L)).ParamName.ShouldBe("path");
    }

    // QA S2: a token with its own $type is typed by it alone, so the edit does not resolve the document (here 2,000 groups
    // each extending a 2,000-token base, expanded to the merge limit on every resolve).
    [Fact]
    public void An_edit_to_an_own_typed_token_does_not_resolve_the_document()
    {
        var json = new System.Text.StringBuilder("{\"base\": {\"$type\": \"number\"");
        for (var i = 0; i < 2000; i++)
        {
            json.Append(", \"t").Append(i).Append("\": {\"$value\": 1}");
        }

        json.Append("}, \"own\": {\"$type\": \"number\", \"$value\": 1}");
        for (var i = 0; i < 2000; i++)
        {
            json.Append(", \"e").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var text = json.Append('}').ToString();
        TokenDocument.Load(text).SetValue("own", 2).Applied.ShouldBeTrue();
        var document = TokenDocument.Load(text);

#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        document.SetValue("own", 3).Applied.ShouldBeTrue();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan((64L * text.Length) + (4L << 20), $"{allocated} bytes for a {text.Length}-character file");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    // QA perf: a group-typed literal token, the common layout (and a per-frame slider edit), is typed from the written tree
    // when no $extends lies between it and the group whose $type applies, so the edit does not resolve the document.
    [Fact]
    public void An_edit_to_a_group_typed_literal_token_does_not_resolve_the_document()
    {
        var json = new System.Text.StringBuilder("{\"base\": {\"$type\": \"number\"");
        for (var i = 0; i < 2000; i++)
        {
            json.Append(", \"t").Append(i).Append("\": {\"$value\": 1}");
        }

        json.Append("}, \"g\": {\"$type\": \"number\", \"inner\": {\"t\": {\"$value\": 1}}}");
        for (var i = 0; i < 2000; i++)
        {
            json.Append(", \"e").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var text = json.Append('}').ToString();
        TokenDocument.Load(text).SetValue("g.inner.t", 2).Applied.ShouldBeTrue();
        var document = TokenDocument.Load(text);

#if NET
        var before = GC.GetAllocatedBytesForCurrentThread();
        document.SetValue("g.inner.t", 3).Applied.ShouldBeTrue();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan((64L * text.Length) + (4L << 20), $"{allocated} bytes for a {text.Length}-character file");
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    // The written tree decides only below the nearest $type with no $extends on the way; otherwise the type comes through
    // the merge (spec 6.4.2, 6.7.3): a group inside an extending group merges with the base's group of the same name.
    [Theory]
    [InlineData("{\"$type\": \"color\", \"base\": {\"sub\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}}, \"ext\": {\"$extends\": \"{base}\", \"sub\": {\"q\": {\"$value\": 2}}}}", "ext.sub.q", true)]
    [InlineData("{\"$type\": \"number\", \"base\": {\"sub\": {\"$type\": \"color\", \"p\": {\"$value\": {}}}}, \"ext\": {\"$extends\": \"{base}\", \"sub\": {\"q\": {\"$value\": 2}}}}", "ext.sub.q", false)]
    [InlineData("{\"$type\": \"color\", \"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\", \"q\": {\"$value\": 2}}}", "ext.q", true)]
    [InlineData("{\"$type\": \"color\", \"base\": {\"$type\": \"color\", \"p\": {\"$value\": {}}}, \"ext\": {\"$extends\": \"{base}\", \"$type\": \"number\", \"q\": {\"$value\": 2}}}", "ext.q", true)]
    [InlineData("{\"$type\": \"number\", \"base\": {\"$type\": \"color\", \"p\": {\"$value\": {}}}, \"ext\": {\"$extends\": \"{base}\", \"sub\": {\"$type\": \"number\", \"q\": {\"$value\": 2}}}}", "ext.sub.q", true)]
    [InlineData("{\"base\": {\"sub\": {\"$type\": \"color\", \"p\": {\"$value\": {}}}}, \"ext\": {\"$extends\": \"{base}\", \"$type\": \"number\", \"sub\": {\"q\": {\"$value\": 2}}}}", "ext.sub.q", false)]
    [InlineData("{\"base\": {\"d\": {\"g\": {\"$type\": \"color\", \"p\": {\"$value\": {}}}}}, \"ext\": {\"$extends\": \"{base}\", \"d\": {\"$type\": \"number\", \"g\": {\"q\": {\"$value\": 2}}}}}", "ext.d.g.q", false)]
    public void A_literal_token_below_an_extends_takes_the_merged_type(string json, string path, bool applies)
    {
        var document = TokenDocument.Load(json);

        if (applies)
        {
            document.SetValue(path, 3).Error.ShouldBeNull();
        }
        else
        {
            EditAssert.Refused(document, d => d.SetValue(path, 3), TokenErrorKind.TypeMismatch).Path.ShouldBe(path);
        }
    }

    private static string[] Describe(IReadOnlyList<TokenError> errors) =>
        errors.Select(e => $"{e.Kind} {e.Severity} {e.Path} {e.Line}:{e.Column}").ToArray();

    private static string Text(byte[] bytes) => new System.Text.UTF8Encoding(false, true).GetString(bytes);

    private static int IndexOf(byte[] bytes, string ascii) => Text(bytes).IndexOf(ascii, StringComparison.Ordinal);
}

using System;
using System.Collections.Generic;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Raw value edits (F03.2): a value of a type the library keeps raw (every official type but <c>number</c> until Phase 10,
/// and non-standard types such as <c>boolean</c>) is set as JSON text, which replaces only the <c>$value</c> text. The
/// text must be one strict JSON value; a <c>number</c> token still takes only a number; and an alias written this way is
/// checked like <see cref="TokenDocument.SetAlias(string, string)"/>.
/// </summary>
public sealed class RawValueEditTests
{
    private static readonly Dictionary<string, Func<TokenDocument, TokenEditResult>> Pairs = new(StringComparer.Ordinal)
    {
        ["set-raw-color"] = d => d.SetRawValue("brand.primary", "{ \"colorSpace\": \"srgb\", \"components\": [0, 0.5, 1], \"alpha\": 0.5 }"),
        ["set-raw-boolean"] = d => d.SetRawValue("flags.godMode", "true"),
        ["set-raw-reindent-gradient"] = d => d.SetRawValue("brand.sunset", Gradient("\r\n", "    ")),
        ["set-raw-multiline-crlf"] = d => d.SetRawValue("brand.primary", "{\n        \"colorSpace\": \"srgb\",\n        \"components\": [0, 0, 1]\n      }"),
    };

    public static TheoryData<string> PairNames { get; } = new(Pairs.Keys);

    public static TheoryData<string, string> LfPairVariants { get; } = EditPairs.WithVariants(["set-raw-color", "set-raw-boolean", "set-raw-reindent-gradient"]);

    [Theory]
    [MemberData(nameof(PairNames))]
    public void Edit_pair_produces_the_after_file_byte_for_byte(string name) => EditPairs.Check(name, Pairs[name]);

    [Theory]
    [MemberData(nameof(LfPairVariants))]
    public void Edit_pair_keeps_its_line_endings_bom_and_indentation(string name, string variant)
    {
        var (before, after) = EditPairs.Variant(name, variant);

        EditPairs.Check($"{name} ({variant})", before, after, Pairs[name]);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\n")]
    public void Line_breaks_in_the_raw_value_become_the_neighbours_line_breaks(string written)
    {
        EditPairs.Check(
            "set-raw-multiline-crlf",
            EditPairs.Before("set-raw-multiline-crlf"),
            EditPairs.After("set-raw-multiline-crlf"),
            d => d.SetRawValue("brand.primary", ("{\n        \"colorSpace\": \"srgb\",\n        \"components\": [0, 0, 1]\n      }").Replace("\n", written)));
    }

    // Continuation lines are indented by their nesting depth, one file indent unit per level past the line holding
    // $value, whatever indentation the caller wrote.
    [Theory]
    [InlineData("\n", "")]
    [InlineData("\n", "\t")]
    [InlineData("\r", "        ")]
    [InlineData("\r\n", "   ")]
    public void Multi_line_raw_value_is_indented_like_its_neighbours(string newline, string indent) =>
        EditPairs.Check("set-raw-reindent-gradient", d => d.SetRawValue("brand.sunset", Gradient(newline, indent)));

    [Theory]
    [InlineData(" true ", "true")]
    [InlineData("\n\t[1, 2]\r\n", "[1, 2]")]
    [InlineData("\"{not an alias\"", "\"{not an alias\"")]
    [InlineData("\r\n\"text\" ", "\"text\"")]
    public void Raw_value_is_written_without_surrounding_whitespace(string json, string written)
    {
        var document = TokenDocument.Load("{\"f\": {\"$type\": \"boolean\", \"$value\": false}}");

        document.SetRawValue("f", json).Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"f\": {\"$type\": \"boolean\", \"$value\": " + written + "}}");
    }

    // Conformance matrix A22 covers the official types only (accepted by default, 2026-11-30): null on a non-standard type
    // is kept raw like any other value of it, and null on an official type would break the token, so it is refused.
    [Fact]
    public void Null_on_a_non_standard_token_is_written()
    {
        var document = TokenDocument.Load("{\"f\": {\"$type\": \"boolean\", \"$value\": false}}");

        document.SetRawValue("f", "null").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"f\": {\"$type\": \"boolean\", \"$value\": null}}");
    }

    [Fact]
    public void Null_on_an_official_token_is_refused_by_A22()
    {
        var document = TokenDocument.Load("{\"c\": {\"$type\": \"cubicBezier\", \"$value\": [0, 0, 1, 1]}}");

        EditAssert.Refused(document, d => d.SetRawValue("c", "null"), TokenErrorKind.TypeMismatch).Path.ShouldBe("c");
    }

    [Theory]
    [InlineData("1.50")]
    [InlineData("-0")]
    [InlineData("1e3")]
    public void Number_token_takes_a_raw_number_as_written(string json)
    {
        var document = TokenDocument.Load("{\"n\": {\"$type\": \"number\", \"$value\": 1}}");

        document.SetRawValue("n", json).Applied.ShouldBeTrue();

        document.FindNode("n")!.RawValue!.Value.GetRawText().ShouldBe(json);
    }

    [Theory]
    [InlineData("{\"g\": {\"$type\": \"number\", \"n\": {\"$value\": 1}}}", "g.n", "\"fast\"")]
    [InlineData("{\"n\": {\"$type\": \"number\", \"$value\": 1}}", "n", "true")]
    [InlineData("{\"n\": {\"$type\": \"number\", \"$value\": 1}}", "n", "{}")]
    [InlineData("{\"n\": {\"$type\": \"number\", \"$value\": 1}}", "n", "null")]
    public void A_value_that_is_not_a_number_on_a_number_token_is_refused(string json, string path, string raw)
    {
        var document = TokenDocument.Load(json);

        var error = EditAssert.Refused(document, d => d.SetRawValue(path, raw), TokenErrorKind.TypeMismatch);

        error.Path.ShouldBe(path);
        error.Message.ShouldContain("number", Case.Sensitive);
    }

    [Fact]
    public void A_number_outside_double_range_on_a_number_token_is_refused()
    {
        var document = TokenDocument.Load("{\"n\": {\"$type\": \"number\", \"$value\": 1}}");

        EditAssert.Refused(document, d => d.SetRawValue("n", "1e400"), TokenErrorKind.NumberOutOfRange).Path.ShouldBe("n");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tru")]
    [InlineData("1 2")]
    [InlineData("{\"a\": 1")]
    [InlineData("[1,]")]
    [InlineData("1 // note")]
    [InlineData("/* note */ 1")]
    [InlineData("'single'")]
    [InlineData("{\"a\": 1}}")]
    public void Raw_text_that_is_not_one_strict_JSON_value_is_refused(string json)
    {
        var document = TokenDocument.Load("{\"f\": {\"$type\": \"boolean\", \"$value\": false}}");

        EditAssert.Refused(document, d => d.SetRawValue("f", json), TokenErrorKind.MalformedJson).Path.ShouldBe("f");
    }

    [Fact]
    public void Raw_text_with_an_unpaired_surrogate_is_refused()
    {
        var document = TokenDocument.Load("{\"f\": {\"$type\": \"string\", \"$value\": \"x\"}}");

        EditAssert.Refused(document, d => d.SetRawValue("f", "\"bad \uDC00\""), TokenErrorKind.InvalidUtf8).Path.ShouldBe("f");
    }

    [Theory]
    [InlineData("\"{nowhere}\"", TokenErrorKind.MissingAliasTarget)]
    [InlineData("\"{g}\"", TokenErrorKind.AliasToGroup)]
    [InlineData("\"{a}\"", TokenErrorKind.CircularAlias)]
    [InlineData("\"{a..b}\"", TokenErrorKind.InvalidAliasSyntax)]
    public void Raw_alias_is_checked_like_SetAlias(string raw, TokenErrorKind kind)
    {
        var document = TokenDocument.Load("{\"$type\": \"number\", \"a\": {\"$value\": 1}, \"g\": {\"x\": {\"$value\": 2}}}");

        EditAssert.Refused(document, d => d.SetRawValue("a", raw), kind).Path.ShouldBe("a");
    }

    [Theory]
    [InlineData("{\"color\": \"{nowhere}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("{\"color\": \"{g}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}", TokenErrorKind.AliasToGroup)]
    public void Composite_raw_value_whose_sub_value_alias_names_no_token_is_refused(string raw, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, "
            + "\"g\": {\"x\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}}, "
            + "\"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}");

        EditAssert.Refused(document, d => d.SetRawValue("b", raw), kind).Path.ShouldBe("b");
    }

    [Fact]
    public void Composite_raw_value_whose_sub_value_alias_names_a_token_is_applied()
    {
        var document = TokenDocument.Load(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, "
            + "\"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"#000\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}");

        document.SetRawValue("b", "{\"color\": \"{c}\", \"width\": {\"value\": 2, \"unit\": \"px\"}, \"style\": \"solid\"}").Error.ShouldBeNull();
    }

    // A token that had no type before the edit has none after it either; the raw value does not make that worse, so it is
    // not refused. A token that had a type keeps it, because a value edit never changes $type.
    [Fact]
    public void Raw_value_on_a_token_that_already_has_no_type_is_applied()
    {
        var document = TokenDocument.Load("{\"t\": {\"$value\": 1}}");

        document.SetRawValue("t", "2").Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\"t\": {\"$value\": 2}}");
    }

    [Fact]
    public void Setting_the_current_text_changes_nothing()
    {
        const string Json = "{\"f\": {\"$type\": \"boolean\", \"$value\": true}}";
        var document = TokenDocument.Load(Json);

        document.SetRawValue("f", " true ").Applied.ShouldBeTrue();

        document.Version.ShouldBe(0);
        document.ToString().ShouldBe(Json);
    }

    [Theory]
    [InlineData("{\"f\": {\"$type\": \"boolean\", \"$value\": true}}", "g", TokenErrorKind.PathNotFound)]
    [InlineData("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"r\": {\"$ref\": \"#/a/$value\"}}", "r", TokenErrorKind.TypeMismatch)]
    [InlineData("{\"f\": {\"$type\": \"boolean\", \"$value\": true, \"$value\": false}}", "f", TokenErrorKind.DuplicateKey)]
    public void Raw_value_on_a_path_that_holds_no_settable_value_is_refused(string json, string path, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(json);

        EditAssert.Refused(document, d => d.SetRawValue(path, "false"), kind).Path.ShouldBe(path);
    }

    // An escaped unpaired surrogate is valid JSON syntax but no text; the reader reports it as an InvalidUtf8 error, so a
    // raw value holding one, as a string or as a member name, would add an error to the document.
    [Theory]
    [InlineData("\"a\\ud800b\"")]
    [InlineData("{\"x\\udc00\": 1}")]
    [InlineData("[1, {\"y\": \"\\udc00\"}]")]
    public void Raw_value_with_an_escaped_unpaired_surrogate_is_refused(string raw)
    {
        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load("{\"c\": {\"$type\": \"color\", \"$value\": \"#fff\"}}", new TokenLoadOptions { Strict = strict });

            EditAssert.Refused(document, d => d.SetRawValue("c", raw), TokenErrorKind.InvalidUtf8).Path.ShouldBe("c");
        }
    }

    [Theory]
    [InlineData("{\"a\": 1, \"a\": 2}")]
    [InlineData("[{\"b\": {\"a\": 1, \"\\u0061\": 2}}]")]
    public void Raw_value_with_a_duplicate_name_is_refused_under_Strict_and_kept_with_a_warning_otherwise(string raw)
    {
        const string Json = "{\"c\": {\"$type\": \"x-raw\", \"$value\": []}}";
        var strict = TokenDocument.Load(Json, new TokenLoadOptions { Strict = true });
        var lenient = TokenDocument.Load(Json);

        EditAssert.Refused(strict, d => d.SetRawValue("c", raw), TokenErrorKind.DuplicateKey).Path.ShouldBe("c");
        lenient.SetRawValue("c", raw).Error.ShouldBeNull();
        lenient.Errors.ShouldContain(e => e.Kind == TokenErrorKind.DuplicateKey && e.Severity == TokenErrorSeverity.Warning);
    }

    // Every wholly braced string inside an object or array value that names no token is refused: in a composite, the typed
    // value's substitution reports it (Phase 10); in a type kept raw, the writer's own check, whatever else the value holds.
    [Theory]
    [InlineData("b", "{ \"color\": \"{nope}\", \"width\": {\"value\": 7, \"unit\": \"px\"}, \"style\": \"solid\" }", TokenErrorKind.MissingAliasTarget)]
    [InlineData("b", "{ \"color\": \"{g}\", \"width\": {\"value\": 7, \"unit\": \"px\"}, \"style\": \"solid\" }", TokenErrorKind.AliasToGroup)]
    [InlineData("x", "{\"x\": \"{nope}\"}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("x", "[[{\"deep\": [\"{g.y.z}\"]}]]", TokenErrorKind.MissingAliasTarget)]
    public void Alias_inside_any_object_or_array_value_that_names_no_token_is_refused(string path, string raw, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, "
            + "\"g\": {\"y\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}}}, "
            + "\"x\": {\"$type\": \"custom\", \"$value\": {}}, "
            + "\"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}");

        EditAssert.Refused(document, d => d.SetRawValue(path, raw), kind).Path.ShouldBe(path);
    }

    [Fact]
    public void Setting_the_current_text_changes_nothing_even_when_an_alias_in_it_names_no_token()
    {
        const string Json = "{\"x\": {\"$type\": \"custom\", \"$value\": {\"a\": \"{nope}\"}}}";
        var document = TokenDocument.Load(Json);

        document.SetRawValue("x", "{\"a\": \"{nope}\"}").Applied.ShouldBeTrue();

        document.Version.ShouldBe(0);
        document.ToString().ShouldBe(Json);
    }

    [Fact]
    public void Null_arguments_throw_ArgumentNullException()
    {
        var document = TokenDocument.Load("{}");

        Should.Throw<ArgumentNullException>(() => document.SetRawValue(null!, "1")).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.SetRawValue("a", null!)).ParamName.ShouldBe("valueJson");
    }

    // The set-raw-reindent-gradient value as a caller might write it: its own line breaks and one indent step per level.
    private static string Gradient(string newline, string indent) => string.Join(newline,
    [
        "[",
        indent + "{",
        indent + indent + "\"color\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]},",
        indent + indent + "\"position\": 0",
        indent + "},",
        indent + "{",
        indent + indent + "\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 1]},",
        indent + indent + "\"position\": 1",
        indent + "}",
        "]",
    ]);
}

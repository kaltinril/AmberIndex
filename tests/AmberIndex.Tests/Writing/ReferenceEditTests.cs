using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Edits against <c>$ref</c> pointers and <c>$extends</c> (F02.5, F02.6 with F03.2, F03.3, F03.5, F03.6): a delete that
/// would leave a pointer or an <c>$extends</c> naming nothing is refused, a value edit that would leave a pointer with no
/// target is refused, a literal is checked against the type the token has after <c>$extends</c>, edits address written
/// tokens only (an inherited path is not one), a <c>$ref</c> object is a token, and only aliases at positions a
/// composite type's parser reads as aliases (matrix A18) count for a known type.
/// </summary>
public sealed class ReferenceEditTests
{
    private const string Number = "{\"$type\": \"number\", \"$value\": 1}";

    [Theory]
    [InlineData("{\"t\": " + Number + ", \"r\": {\"$ref\": \"#/t/$value\"}}", "t", "r")]
    [InlineData("{\"t\": " + Number + ", \"r\": {\"$ref\": \"#/t\"}}", "t", "r")]
    [InlineData("{\"t\": " + Number + ", \"r\": {\"$type\": \"number\", \"$value\": {\"$ref\": \"#/t/$value\"}}}", "t", "r")]
    [InlineData("{\"a/b~c\": " + Number + ", \"r\": {\"$ref\": \"#/a~1b~0c/$value\"}}", "a/b~c", "r")]
    [InlineData("{\"g\": {\"t\": " + Number + "}, \"r\": {\"$ref\": \"#/g/t/$value\"}}", "g", "r")]
    [InlineData("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, \"x\": {\"$type\": \"custom\", \"$value\": {\"k\": {\"$ref\": \"#/c/$value/components/0\"}}}}", "c", "x")]
    public void Deleting_what_a_pointer_names_is_refused(string json, string path, string referrer)
    {
        var document = TokenDocument.Load(json);

        var error = EditAssert.Refused(document, d => d.Delete(path), TokenErrorKind.MissingPointerTarget);

        error.Path.ShouldBe(path);
        error.Message.ShouldContain($"'{referrer}'", Case.Sensitive);
    }

    [Theory]
    [InlineData("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\"}}", "base")]
    [InlineData("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"#/base\"}}", "base")]
    [InlineData("{\"b/x~\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"#/b~1x~0\"}}", "b/x~")]
    [InlineData("{\"base\": {\"sub\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}}, \"ext\": {\"$extends\": \"{base.sub}\"}}", "base")]
    public void Deleting_what_an_extends_names_is_refused(string json, string path)
    {
        var document = TokenDocument.Load(json);

        var error = EditAssert.Refused(document, d => d.Delete(path), TokenErrorKind.MissingExtendsTarget);

        error.Path.ShouldBe(path);
        error.Message.ShouldContain("'ext'", Case.Sensitive);
    }

    // The pointer names the inherited copy ext.p, not base.p, so only resolution sees that deleting base.p leaves it
    // pointing at nothing; the resolution backstop refuses it.
    [Fact]
    public void Deleting_what_a_pointer_reaches_through_extends_is_refused()
    {
        var document = TokenDocument.Load(
            "{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}, \"q\": {\"$value\": 2}}, \"ext\": {\"$extends\": \"{base}\"}, \"r\": {\"$ref\": \"#/ext/p/$value\"}}");

        EditAssert.Refused(document, d => d.Delete("base.p"), TokenErrorKind.MissingPointerTarget).Path.ShouldBe("base.p");
        document.Delete("base.q").Error.ShouldBeNull();
    }

    // QA B1: the delete removes an error (base.sub.bad has no type) and makes another (r's alias names the inherited copy
    // x.sub.t, which goes with base.sub), so counting errors cannot see it; pairing tokens by path does.
    [Fact]
    public void Delete_that_fixes_one_error_and_breaks_another_token_is_refused()
    {
        var document = TokenDocument.Load(
            "{\"base\":{\"sub\":{\"bad\":{\"$value\":1},\"t\":{\"$type\":\"number\",\"$value\":1}}},\"x\":{\"$extends\":\"{base}\"},\"r\":{\"$type\":\"number\",\"$value\":\"{x.sub.t}\"}}");

        var error = EditAssert.Refused(document, d => d.Delete("base.sub"), TokenErrorKind.MissingAliasTarget);

        error.Path.ShouldBe("base.sub");
        error.Message.ShouldContain("'r'", Case.Sensitive);
    }

    // QA B1: the new local x.t (a color) fixes w and breaks r, whose own $type is number.
    [Fact]
    public void Add_that_fixes_one_error_and_breaks_another_token_is_refused()
    {
        var document = TokenDocument.Load(
            "{\"base\":{\"t\":{\"$type\":\"number\",\"$value\":1}},\"x\":{\"$extends\":\"{base}\"},\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"},\"w\":{\"$type\":\"color\",\"$value\":\"{x.t}\"}}");

        var error = EditAssert.Refused(document, d => d.AddToken("x.t", "color", "\"#fff\"", null), TokenErrorKind.TypeMismatch);

        error.Path.ShouldBe("x.t");
        error.Message.ShouldContain("'r'", Case.Sensitive);
    }

    // QA B2: an empty group can change resolution where $extends merges by path: a local group x.t replaces the inherited
    // token x.t that r names.
    [Theory]
    [InlineData("\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"}", TokenErrorKind.AliasToGroup)]
    [InlineData("\"r\":{\"$ref\":\"#/x/t\"}", TokenErrorKind.PointerTargetNotToken)]
    public void Group_that_replaces_an_inherited_token_a_reference_names_is_refused(string referrer, TokenErrorKind kind)
    {
        var document = TokenDocument.Load("{\"base\":{\"t\":{\"$type\":\"number\",\"$value\":1}},\"x\":{\"$extends\":\"{base}\"}," + referrer + "}");

        var error = EditAssert.Refused(document, d => d.AddGroup("x.t"), kind);

        error.Path.ShouldBe("x.t");
        error.Message.ShouldContain("'r'", Case.Sensitive);
    }

    [Fact]
    public void Group_added_where_extends_merges_nothing_a_reference_names_is_applied()
    {
        var document = TokenDocument.Load("{\"base\":{\"t\":{\"$type\":\"number\",\"$value\":1}},\"x\":{\"$extends\":\"{base}\"},\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"}}");

        document.AddGroup("x.u").Error.ShouldBeNull();
    }

    // QA V1: a number written over an array keeps the inherited copy x.t typed by x's $type, whose typed check (F10.8,
    // F10.9; an error in both modes) then rejects the number; any non-number old value goes through resolution.
    [Theory]
    [InlineData("[0,0,1,1]", "cubicBezier")]
    [InlineData("[\"Arial\"]", "fontFamily")]
    public void A_number_over_a_value_an_extending_group_types_otherwise_is_checked(string value, string type)
    {
        var json = "{\"base\":{\"$type\":\"number\",\"t\":{\"$value\":" + value + "}},\"x\":{\"$type\":\"" + type + "\",\"$extends\":\"{base}\"}}";

        foreach (var strict in new[] { true, false })
        {
            var document = TokenDocument.Load(json, new TokenLoadOptions { Strict = strict });

            var error = EditAssert.Refused(document, d => d.SetValue("base.t", 5), TokenErrorKind.TypeMismatch);

            error.Path.ShouldBe("base.t");
        }
    }

    // QA V2: a group added where an alias or pointer names a missing token turns that error into one of another kind (a
    // group is no token), with or without an unrelated $extends in the document.
    [Theory]
    [InlineData("\"r\":{\"$type\":\"number\",\"$value\":\"{g}\"}", "", TokenErrorKind.AliasToGroup)]
    [InlineData("\"r\":{\"$type\":\"number\",\"$value\":\"{g}\"}", ",\"b\":{\"t\":" + Number + "},\"e\":{\"$extends\":\"{b}\"}", TokenErrorKind.AliasToGroup)]
    [InlineData("\"r\":{\"$type\":\"number\",\"$ref\":\"#/g\"}", "", TokenErrorKind.PointerTargetNotToken)]
    [InlineData("\"r\":{\"$type\":\"number\",\"$ref\":\"#/g\"}", ",\"b\":{\"t\":" + Number + "},\"e\":{\"$extends\":\"{b}\"}", TokenErrorKind.PointerTargetNotToken)]
    public void Group_added_where_a_reference_names_a_missing_token_is_refused(string referrer, string extends, TokenErrorKind kind)
    {
        var document = TokenDocument.Load("{" + referrer + extends + "}");

        EditAssert.Refused(document, d => d.AddGroup("g"), kind).Path.ShouldBe("g");
    }

    // QA F1: under $extends, a number written over an alias or a $ref retypes the inherited copies (x.t takes x's color
    // once its value is a literal, and a number is no color, so x.t breaks since F10.3), so r, which names x.t, would
    // stop resolving.
    [Theory]
    [InlineData("\"{n}\"")]
    [InlineData("{\"$ref\":\"#/n/$value\"}")]
    public void A_number_over_a_reference_that_retypes_inherited_copies_is_refused(string value)
    {
        var document = TokenDocument.Load(
            "{\"n\":{\"$type\":\"number\",\"$value\":1},\"base\":{\"$type\":\"number\",\"t\":{\"$value\":" + value + "}},\"x\":{\"$type\":\"color\",\"$extends\":\"{base}\"},\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"}}");

        var error = EditAssert.Refused(document, d => d.SetValue("base.t", 5), TokenErrorKind.DependsOnBrokenToken);

        error.Path.ShouldBe("base.t");
        error.Message.ShouldContain("'r'", Case.Sensitive);
    }

    // QA N-a: past the path budget, the inherited copy the pairing finds broken may have no reported error of its own;
    // its kind comes from its break (here the type mismatch reported at the token it is copied from), not a made-up one.
    [Fact]
    public void A_break_at_an_unreported_inherited_copy_is_refused_with_its_own_kind()
    {
        var name = new string('L', 100_000);
        var json = new System.Text.StringBuilder("{\"base\": {\"")
            .Append(name).Append("\": {\"$value\": 1}, \"good\": {\"$type\": \"number\", \"$value\": 1}, \"dep\": {\"$type\": \"number\", \"$value\": \"{x150.good}\"}}");
        for (var i = 0; i < 200; i++)
        {
            json.Append(", \"x").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var document = TokenDocument.Load(json.Append('}').ToString());
        Resolving.TokenResolver.Resolve(document).Errors.ShouldContain(e => e.Kind == TokenErrorKind.ExtendsTooLarge, "the repro is past the budget");

        EditAssert.Refused(document, d => d.AddToken("x150.good", "color", "\"#fff\"", null), TokenErrorKind.TypeMismatch).Path.ShouldBe("x150.good");
    }

    // QA L1: past the $extends path budget (ExtendsTooLarge), a fix frees budget, and inherited copies that were not
    // listed before appear with errors they always had; those are not errors the edit made.
    [Fact]
    public void A_fix_in_a_document_past_the_extends_budget_is_applied()
    {
        var name = new string('L', 100_000);
        var json = new System.Text.StringBuilder("{\"n\": {\"$type\": \"number\", \"$value\": 1}, \"base\": {\"")
            .Append(name).Append("\": {\"$value\": 1}, \"bad2\": {\"$value\": 2}}");
        for (var i = 0; i < 200; i++)
        {
            json.Append(", \"x").Append(i).Append("\": {\"$extends\": \"{base}\"}");
        }

        var text = json.Append('}').ToString();
        var before = TokenDocument.Load(text);
        Resolving.TokenResolver.Resolve(before).Errors.ShouldContain(e => e.Kind == TokenErrorKind.ExtendsTooLarge, "the repro is past the budget");

        before.SetAlias("base." + name, "n").Error.ShouldBeNull();
        TokenDocument.Load(text).Delete("base." + name).Error.ShouldBeNull();
    }

    // QA L2: deleting a local token that only repeats the inherited one leaves the inherited token at the same path, so
    // an alias to it still resolves.
    [Theory]
    [InlineData("\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"}")]
    [InlineData("\"r\":{\"$type\":\"number\",\"$ref\":\"#/x/t/$value\"}")]
    public void Deleting_a_local_override_the_inherited_token_still_fills_is_applied(string referrer)
    {
        var document = TokenDocument.Load("{\"base\":{\"t\":" + Number + "},\"x\":{\"$extends\":\"{base}\",\"t\":" + Number + "}," + referrer + "}");

        document.Delete("x.t").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"base\":{\"t\":" + Number + "},\"x\":{\"$extends\":\"{base}\"}," + referrer + "}");
    }

    [Theory]
    [InlineData("\"r\":{\"$type\":\"number\",\"$value\":\"{x.t}\"}", TokenErrorKind.TypeMismatch)]
    [InlineData("\"r\":{\"$type\":\"number\",\"$ref\":\"#/x/t/$value\"}", TokenErrorKind.TypeMismatch)]
    public void Deleting_a_local_override_that_exposes_an_inherited_token_of_another_type_is_refused(string referrer, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(
            "{\"base\":{\"t\":{\"$type\":\"color\",\"$value\":{\"colorSpace\":\"srgb\",\"components\":[0,0,0]}}},\"x\":{\"$extends\":\"{base}\",\"t\":" + Number + "}," + referrer + "}");

        var error = EditAssert.Refused(document, d => d.Delete("x.t"), kind);

        error.Path.ShouldBe("x.t");
        error.Message.ShouldContain("'r'", Case.Sensitive);
    }

    [Fact]
    public void Deleting_a_group_with_the_extends_that_names_it_is_applied()
    {
        var document = TokenDocument.Load("{\"all\": {\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{all.base}\", \"r\": {\"$ref\": \"#/all/base/p/$value\"}}}, \"z\": {}}");

        document.Delete("all").Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"z\": {}}");
    }

    [Fact]
    public void Value_edit_that_leaves_a_pointer_with_no_target_is_refused()
    {
        var document = TokenDocument.Load(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, \"p\": {\"$type\": \"number\", \"$ref\": \"#/c/$value/components/0\"}}");

        var error = EditAssert.Refused(document, d => d.SetRawValue("c", "\"#fff\""), TokenErrorKind.MissingPointerTarget);

        error.Path.ShouldBe("c");
        error.Message.ShouldContain("'p'", Case.Sensitive);
    }

    // The token's literal type comes from the resolver, after $extends (spec 6.4.2, 6.7.3; matrix A12).
    [Fact]
    public void Literal_is_checked_against_the_type_inherited_through_extends()
    {
        var document = TokenDocument.Load("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"$type\": \"color\", \"ext\": {\"$extends\": \"{base}\", \"x\": {\"$value\": 2}}}");

        EditAssert.Refused(document, d => d.SetRawValue("ext.x", "\"abc\""), TokenErrorKind.TypeMismatch).Path.ShouldBe("ext.x");
        EditAssert.Refused(document, d => d.AddToken("ext.y", null, "\"abc\"", null), TokenErrorKind.TypeMismatch).Path.ShouldBe("ext.y");
        document.AddToken("ext.y", null, "3", null).Error.ShouldBeNull();
        document.SetRawValue("ext.x", "4").Error.ShouldBeNull();
    }

    public static TheoryData<string> Variants { get; } = new(EditPairs.VariantNames);

    // T03.2.1, T02.6.2: a token groups inherit through $extends is edited where it is defined, and every inherited copy
    // takes the new value; the inherited path itself is no written token (below).
    [Theory]
    [MemberData(nameof(Variants))]
    public void Edit_to_a_token_inherited_through_extends_lands_on_its_defining_text(string variant)
    {
        var (before, after) = EditPairs.Variant("set-value-extends", variant);

        EditPairs.Check($"set-value-extends ({variant})", before, after, d => d.SetValue("base.speed", 140));

        var document = TokenDocument.Load(before);
        document.SetValue("base.speed", 140).Applied.ShouldBeTrue();
        Resolving.TokenResolver.Resolve(document).TryGet("boss.speed", out var inherited).ShouldBeTrue();
        inherited.Value!.Value.GetRawText().ShouldBe("140");
    }

    [Fact]
    public void An_inherited_path_is_not_a_written_token_and_is_refused()
    {
        var document = TokenDocument.Load("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\"}}");

        EditAssert.Refused(document, d => d.SetRawValue("ext.p", "2"), TokenErrorKind.PathNotFound);
        EditAssert.Refused(document, d => d.SetAlias("ext.p", "base.p"), TokenErrorKind.PathNotFound);
        EditAssert.Refused(document, d => d.SetDescription("ext.p", "x"), TokenErrorKind.PathNotFound);
        EditAssert.Refused(document, d => d.Delete("ext.p"), TokenErrorKind.PathNotFound);
    }

    // Adding at a path that exists only by inheritance writes a local token, which replaces the inherited one whole (spec
    // 6.4.3): the caller asked for that token, unlike an edit to an inherited path, which is refused rather than turned
    // into an override.
    [Fact]
    public void Adding_a_token_at_a_path_that_exists_only_by_inheritance_writes_a_local_token()
    {
        var document = TokenDocument.Load("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\"}}");

        document.AddToken("ext.p", null, "5", null).Error.ShouldBeNull();

        document.ToString().ShouldBe("{\"base\": {\"$type\": \"number\", \"p\": {\"$value\": 1}}, \"ext\": {\"$extends\": \"{base}\", \"p\": {\"$value\": 5}}}");
        var resolved = Resolving.TokenResolver.Resolve(document);
        resolved.TryGet("ext.p", out var local).ShouldBeTrue();
        local.IsInherited.ShouldBeFalse();
        local.Value!.Value.GetRawText().ShouldBe("5");
        resolved.TryGet("base.p", out var original).ShouldBeTrue();
        original.Value!.Value.GetRawText().ShouldBe("1");
    }

    // Matrix A07: a $ref object is a token whose own $type and $description apply; its value is the pointer target.
    [Fact]
    public void A_ref_object_is_a_token()
    {
        var document = TokenDocument.Load("{\"t\": " + Number + ", \"r\": {\"$type\": \"number\", \"$ref\": \"#/t/$value\"}}");

        document.SetDescription("r", "Points at t.").Error.ShouldBeNull();
        document.ToString().ShouldBe("{\"t\": " + Number + ", \"r\": {\"$type\": \"number\", \"$ref\": \"#/t/$value\", \"$description\": \"Points at t.\"}}");
        EditAssert.Refused(document, d => d.SetRawValue("r", "2"), TokenErrorKind.TypeMismatch);
        EditAssert.Refused(document, d => d.SetAlias("r", "t"), TokenErrorKind.TypeMismatch);
        EditAssert.Refused(document, d => d.AddToken("r.x", "number", "1", null), TokenErrorKind.ValueAndChildren);
        document.Delete("r").Error.ShouldBeNull();
    }

    // Matrix A18: a braced string counts as an alias only where a known type's parser reads one; a raw type keeps the
    // any-braced-string rule. These values stay usable, so the edits apply.
    [Theory]
    [InlineData("c", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0], \"hex\": \"{nope}\"}")]
    [InlineData("b", "{\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\", \"note\": \"{nope}\"}")]
    [InlineData("d", "{\"value\": 2, \"unit\": \"px\", \"label\": \"{nope}\"}")]
    public void Braced_string_where_the_type_reads_no_alias_is_applied(string path, string raw)
    {
        var document = TokenDocument.Load(
            "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, "
            + "\"d\": {\"$type\": \"dimension\", \"$value\": {\"value\": 1, \"unit\": \"px\"}}, "
            + "\"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": \"solid\"}}}");

        document.SetRawValue(path, raw).Error.ShouldBeNull();
    }

    [Fact]
    public void Deleting_what_a_braced_string_names_where_the_type_reads_no_alias_is_applied()
    {
        var document = TokenDocument.Load(
            "{\"t\": " + Number + ", \"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0], \"hex\": \"{t}\"}}}");

        document.Delete("t").Error.ShouldBeNull();
    }
}

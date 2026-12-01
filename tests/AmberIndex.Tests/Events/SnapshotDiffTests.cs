using System.Collections.Generic;
using System.Linq;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.2 snapshot diff (object model section 6, "Diff for change events"): two resolved states compare by path and
/// resolved value, never by text, so a change that alters no resolved value yields nothing. Numbers compare by
/// <see cref="double"/> equality; raw values by their JSON with insignificant whitespace and comments removed
/// (project_decisions.md, Architecture, raw lookup line). Assertions compare the whole change list.
/// </summary>
public sealed class SnapshotDiffTests
{
    [Fact]
    public void A_changed_value_is_reported_with_old_and_new()
    {
        Diff("""{"$type": "number", "a": {"$value": 1}, "b": {"$value": 2}}""", """{"$type": "number", "a": {"$value": 3}, "b": {"$value": 2}}""")
            .ShouldBe([("a", TokenChangeKind.Updated, "number 1", "number 3")]);
    }

    // Every token that resolves through a changed target changes too, in document order.
    [Fact]
    public void A_changed_alias_target_reports_every_token_resolving_through_it()
    {
        Diff(
            """{"$type": "number", "a": {"$value": 1}, "b": {"$value": "{a}"}, "c": {"$ref": "#/b"}, "d": {"$value": 9}}""",
            """{"$type": "number", "a": {"$value": 2}, "b": {"$value": "{a}"}, "c": {"$ref": "#/b"}, "d": {"$value": 9}}""")
            .ShouldBe([("a", TokenChangeKind.Updated, "number 1", "number 2"), ("b", TokenChangeKind.Updated, "number 1", "number 2"), ("c", TokenChangeKind.Updated, "number 1", "number 2")]);
    }

    // Formatting, a description, number spelling and an alias that still resolves to the same value change nothing.
    [Fact]
    public void A_text_change_that_alters_no_resolved_value_yields_nothing()
    {
        Diff(
            """{"$type": "number", "a": {"$value": 1.0}, "b": {"$value": "{a}"}, "c": {"$value": 5}, "d": {"$value": 5}}""",
            """
            {
              // reformatted
              "$type": "number",
              "a": {"$value": 1.00, "$description": "now described"},
              "c": {"$value": 5},
              "b": {"$value": 1},
              "d": {"$value": "{c}"},
            }
            """).ShouldBeEmpty();
    }

    [Fact]
    public void Added_and_removed_paths_have_no_old_or_no_new_value()
    {
        Diff(
            """{"$type": "number", "a": {"$value": 1}, "gone": {"$value": 5}}""",
            """{"$type": "number", "a": {"$value": 1}, "new": {"$value": 4}}""")
            .ShouldBe([("new", TokenChangeKind.Added, null, "number 4"), ("gone", TokenChangeKind.Removed, "number 5", null)]);
    }

    // A later state's group at a token's path: the token is removed and the group's tokens are added.
    [Fact]
    public void A_token_replaced_by_a_group_is_removed_and_its_children_added()
    {
        Diff("""{"$type": "number", "a": {"$value": 1}}""", """{"$type": "number", "a": {"x": {"$value": 2}}}""")
            .ShouldBe([("a.x", TokenChangeKind.Added, null, "number 2"), ("a", TokenChangeKind.Removed, "number 1", null)]);
    }

    // The same number under another type is another value (Q14 lets a later layer change $type).
    [Fact]
    public void A_type_change_is_a_change()
    {
        Diff("""{"a": {"$type": "number", "$value": 1}}""", """{"a": {"$type": "vendor.size", "$value": 1}}""")
            .ShouldBe([("a", TokenChangeKind.Updated, "number 1", "vendor.size 1")]);
        Diff("""{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""", """{"c": {"$type": "vendor.color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""")
            .Select(c => (c.Item1, c.Item2)).ShouldBe([("c", TokenChangeKind.Updated)]);
    }

    // T07.2.3: raw values compare by their JSON with whitespace and comments removed; numbers inside by value.
    [Fact]
    public void Raw_values_ignore_whitespace_and_comments_and_compare_numbers_by_value()
    {
        const string Before = """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""";

        Diff(Before, "{\"c\": {\"$type\": \"color\", \"$value\": {\n  \"colorSpace\": \"srgb\", /* red */\n  \"components\": [1.0, -0, 0e0],\n}}}").ShouldBeEmpty();
        Diff(Before, """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""").ShouldBeEmpty();
        Diff(Before, """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0.5]}}}""")
            .ShouldBe([("c", TokenChangeKind.Updated, "color {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}", "color {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0.5]}")]);
        Diff(Before, """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0], "alpha": 0.5}}}""").Single().Item2
            .ShouldBe(TokenChangeKind.Updated);
        Diff(Before, """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 1, 0]}}}""").Single().Item2
            .ShouldBe(TokenChangeKind.Updated);
    }

    // A typed value compares by what it resolves to: an alias inside a composite changes it when its target changes, though
    // the composite's own text does not (QA on the release candidate, finding 1).
    [Theory]
    [InlineData(
        """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}, "b": {"$type": "border", "$value": {"color": "{c}", "width": {"value": 1, "unit": "px"}, "style": "solid"}}}""",
        """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 1, 0]}}, "b": {"$type": "border", "$value": {"color": "{c}", "width": {"value": 1, "unit": "px"}, "style": "solid"}}}""",
        "c", "b")]
    [InlineData(
        """{"lh": {"$type": "number", "$value": 1.5}, "t": {"$type": "typography", "$value": {"fontFamily": "Arial", "fontSize": {"value": 16, "unit": "px"}, "fontWeight": 400, "letterSpacing": {"value": 0, "unit": "px"}, "lineHeight": "{lh}"}}}""",
        """{"lh": {"$type": "number", "$value": 2}, "t": {"$type": "typography", "$value": {"fontFamily": "Arial", "fontSize": {"value": 16, "unit": "px"}, "fontWeight": 400, "letterSpacing": {"value": 0, "unit": "px"}, "lineHeight": "{lh}"}}}""",
        "lh", "t")]
    public void A_composite_changes_when_an_alias_inside_it_resolves_to_another_value(string before, string after, string target, string composite)
    {
        Diff(before, after).Select(c => (c.Path, c.Kind)).ShouldBe([(target, TokenChangeKind.Updated), (composite, TokenChangeKind.Updated)]);
    }

    // The members of a typed value in another order, or a default written out, are the same value (finding 7).
    [Fact]
    public void A_typed_value_written_another_way_is_not_a_change()
    {
        Diff("""{"d": {"$type": "dimension", "$value": {"value": 1, "unit": "px"}}}""", """{"d": {"$type": "dimension", "$value": {"unit": "px", "value": 1}}}""").ShouldBeEmpty();
        Diff(
            """{"c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}}""",
            """{"c": {"$type": "color", "$value": {"components": [1, 0, 0], "alpha": 1, "colorSpace": "srgb"}}}""").ShouldBeEmpty();
    }

    [Fact]
    public void A_token_with_no_value_on_either_side_is_not_a_change()
    {
        Diff("""{"$type": "number", "a": {"$value": "x"}}""", """{"$type": "number", "a": {"$value": "y"}}""").ShouldBeEmpty();
    }

    private static List<(string Path, TokenChangeKind Kind, string? Old, string? New)> Diff(string before, string after) =>
        SnapshotDiff.Compute(TokenResolver.Resolve(TokenDocument.Load(before)).Root, TokenResolver.Resolve(TokenDocument.Load(after)).Root)
            .Select(c => (c.Path, c.Kind, Show(c.OldValue), Show(c.NewValue))).ToList();

    private static string? Show(TokenValue? value) => value is { } v
        ? v.Type + " " + (v.Kind == TokenValueKind.Number ? v.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : v.Raw.GetRawText())
        : null;
}

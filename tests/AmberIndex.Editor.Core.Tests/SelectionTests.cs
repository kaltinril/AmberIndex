using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F04.1, F04.4, F04.5: selecting a node shows its details, a number's resolved value and any other type's raw JSON.</summary>
public sealed class SelectionTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "$description": "Enemy tuning",
            "Speed": { "$value": 120, "$description": "Walk speed" },
            "Boss": {
              "Health": { "$value": 900, "$deprecated": "Use Enemy.Boss.Hp" },
              "Hp": { "$value": "{Enemy.Speed}" },
              "Old": { "$value": 1.50, "$deprecated": true }
            }
          },
          "color": {
            "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] }, "$extensions": { "com.example": { "tool": "x" } } }
          },
          "broken": { "$type": "number", "$value": "{nowhere}" }
        }
        """;

    [Fact]
    public async Task Selecting_a_number_token_shows_its_path_type_resolved_value_and_description()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Speed").ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        var details = editor.Details.ShouldNotBeNull();
        details.Path.ShouldBe("Enemy.Speed");
        details.IsGroup.ShouldBeFalse();
        details.Type.ShouldBe("number");
        details.Kind.ShouldBe(TokenValueKind.Number);
        details.Value.ShouldBe("120");
        details.Description.ShouldBe("Walk speed");
        details.IsDeprecated.ShouldBeFalse();
        details.DeprecationReason.ShouldBeNull();
        details.Extensions.ShouldBeNull();
        details.IsInherited.ShouldBeFalse();
        details.IsInError.ShouldBeFalse();
        details.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_number_shows_its_resolved_value_not_its_source_text()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Boss.Old");

        editor.Details.ShouldNotBeNull().Value.ShouldBe("1.5");
    }

    [Fact]
    public async Task An_alias_shows_the_value_it_resolves_to_and_the_type_it_takes_from_its_target()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Boss.Hp");

        var details = editor.Details.ShouldNotBeNull();
        details.Type.ShouldBe("number");
        details.Value.ShouldBe("120");
    }

    [Fact]
    public async Task An_alias_gives_its_reference_as_written_and_a_literal_gives_none()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Boss.Hp");
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{Enemy.Speed}");

        editor.Select("Enemy.Speed");
        editor.Details.ShouldNotBeNull().Alias.ShouldBeNull();
    }

    [Fact]
    public async Task A_deprecated_token_shows_the_badge_and_its_reason()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Boss.Health");
        editor.Details.ShouldNotBeNull().IsDeprecated.ShouldBeTrue();
        editor.Details.DeprecationReason.ShouldBe("Use Enemy.Boss.Hp");

        editor.Select("Enemy.Boss.Old");
        editor.Details.ShouldNotBeNull().IsDeprecated.ShouldBeTrue();
        editor.Details.DeprecationReason.ShouldBeNull();
    }

    [Fact]
    public async Task A_typed_value_other_than_a_number_shows_its_raw_JSON_and_its_extensions_as_written()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("color.accent");

        var details = editor.Details.ShouldNotBeNull();
        details.Type.ShouldBe("color");
        details.Kind.ShouldBe(TokenValueKind.Color);
        details.Value.ShouldBe("""{ "colorSpace": "srgb", "components": [1, 0.5, 0] }""");
        details.Extensions.ShouldBe("""{ "com.example": { "tool": "x" } }""");
    }

    // Phase 10 resolves the single-value types to typed values; the editor still shows and edits them as raw JSON, and
    // only a number as a number.
    [Theory]
    [InlineData("dimension", "{\"value\": 16, \"unit\": \"px\"}", TokenValueKind.Dimension)]
    [InlineData("duration", "{\"value\": 0.5, \"unit\": \"s\"}", TokenValueKind.Duration)]
    [InlineData("fontWeight", "\"bold\"", TokenValueKind.FontWeight)]
    [InlineData("fontFamily", "[\"Inter\", \"sans-serif\"]", TokenValueKind.FontFamily)]
    [InlineData("color", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}", TokenValueKind.Color)]
    [InlineData("cubicBezier", "[0.42, 0, 0.58, 1]", TokenValueKind.CubicBezier)]
    public async Task A_typed_single_value_type_shows_and_edits_as_raw_JSON(string type, string value, TokenValueKind kind)
    {
        var editor = await Editors.OpenAsync("{ \"t\": { \"$type\": \"" + type + "\", \"$value\": " + value + " } }");

        editor.Select("t");

        var details = editor.Details.ShouldNotBeNull();
        details.Kind.ShouldBe(kind);
        details.Value.ShouldBe(value);
        editor.ValueEditKind.ShouldBe(ValueEditKind.RawJson);
    }

    [Fact]
    public async Task A_non_standard_type_shows_its_raw_JSON()
    {
        var editor = await Editors.OpenAsync("""{ "flag": { "$type": "boolean", "$value": true } }""");

        editor.Select("flag");

        var details = editor.Details.ShouldNotBeNull();
        details.Type.ShouldBe("boolean");
        details.Value.ShouldBe("true");
    }

    [Fact]
    public async Task Selecting_a_group_shows_its_type_and_description_and_no_value()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy");

        var details = editor.Details.ShouldNotBeNull();
        details.IsGroup.ShouldBeTrue();
        details.Type.ShouldBe("number");
        details.Description.ShouldBe("Enemy tuning");
        details.Value.ShouldBeNull();
    }

    [Fact]
    public async Task A_token_in_error_shows_its_errors_and_no_value()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("broken");

        var details = editor.Details.ShouldNotBeNull();
        details.IsInError.ShouldBeTrue();
        details.Value.ShouldBeNull();
        details.Errors.ShouldHaveSingleItem().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
    }

    [Fact]
    public async Task An_inherited_token_is_marked_inherited()
    {
        var editor = await Editors.OpenAsync("""{ "base": { "$type": "number", "a": { "$value": 1 } }, "derived": { "$extends": "{base}" } }""");

        editor.Select("derived.a");

        var details = editor.Details.ShouldNotBeNull();
        details.IsInherited.ShouldBeTrue();
        details.Value.ShouldBe("1");
    }

    [Fact]
    public async Task Selecting_a_token_inside_collapsed_groups_expands_them_so_it_is_visible()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Boss.Hp");

        editor.VisibleNodes.Select(n => n.Path).ShouldContain("Enemy.Boss.Hp");
        editor.Roots[0].IsExpanded.ShouldBeTrue();
    }

    [Fact]
    public async Task Selecting_raises_PropertyChanged_for_the_selection_and_details()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Boss.Hp");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.Select("Enemy.Speed");

        changed.ShouldBe([nameof(EditorViewModel.SelectedNode), nameof(EditorViewModel.Details)], ignoreOrder: true);
    }

    [Fact]
    public async Task Selecting_a_visible_node_through_the_property_shows_its_details()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.SelectedNode = editor.Roots[1];

        editor.Details.ShouldNotBeNull().Path.ShouldBe("color");
    }

    [Fact]
    public async Task Clearing_the_selection_clears_the_details()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy");

        editor.SelectedNode = null;

        editor.Details.ShouldBeNull();
    }

    [Fact]
    public async Task Selecting_an_unknown_path_returns_false_and_keeps_the_selection()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.Select("Enemy.Nope").ShouldBeFalse();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task A_node_from_an_earlier_file_cannot_be_selected()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game).Returns("a.tokens.json", Game));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        var stale = editor.Roots[0];
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        Should.Throw<ArgumentException>(() => editor.SelectedNode = stale).ParamName.ShouldBe("value");
    }
}

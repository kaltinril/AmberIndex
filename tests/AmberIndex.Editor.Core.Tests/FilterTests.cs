using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F19.3: searching the tree by path substring, fuzzy match and description, filtering by type, deprecation and errors;
/// matches show with their groups expanded and a count, clearing restores the expansion; group token counts.
/// </summary>
public sealed class FilterTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120, "$description": "Run pace" },
            "Hp": { "$value": "{Enemy.Speed}" },
            "Boss": {
              "Health": { "$value": 900, "$deprecated": true },
              "Spread": { "$value": 3 }
            }
          },
          "Hud": {
            "Scale": { "$type": "number", "$value": 1 },
            "Tint": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } },
            "Broken": { "$type": "number", "$value": "{missing}" }
          },
          "Gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } }
        }
        """;

    private static string[] Visible(EditorViewModel editor) => editor.VisibleNodes.Select(n => n.Path).ToArray();

    [Fact]
    public async Task A_path_substring_shows_the_matches_and_their_groups_expanded_with_a_count()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.FilterText = "boss.h";

        editor.IsFilterActive.ShouldBeTrue();
        Visible(editor).ShouldBe(["Enemy", "Enemy.Boss", "Enemy.Boss.Health"]);
        editor.FilterMatchCount.ShouldBe(1);
        editor.FilterMatches.Single().Path.ShouldBe("Enemy.Boss.Health");
        editor.Roots[0].IsExpanded.ShouldBeTrue();
        editor.Roots[0].IsFilterMatch.ShouldBeFalse();
        editor.Roots[0].Children[2].Children[0].IsFilterMatch.ShouldBeTrue();
    }

    [Fact]
    public async Task A_fuzzy_query_matches_a_subsequence_ranked_below_substring_matches()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.FilterText = "spd";

        editor.FilterMatches.Select(n => n.Path).ShouldBe(["Enemy.Speed", "Enemy.Boss.Spread"]);
        Visible(editor).ShouldBe(["Enemy", "Enemy.Speed", "Enemy.Boss", "Enemy.Boss.Spread"]);

        editor.FilterText = "sp";
        editor.FilterMatches.Select(n => n.Path).Take(2).ShouldBe(["Enemy.Speed", "Enemy.Boss.Spread"]);

        editor.FilterFuzzy = false;
        editor.FilterText = "spd";
        editor.FilterMatchCount.ShouldBe(0);
        Visible(editor).ShouldBeEmpty();
    }

    [Fact]
    public async Task Exact_and_prefix_name_matches_rank_first()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.FilterText = "hp";

        editor.FilterMatches.First().Path.ShouldBe("Enemy.Hp");
    }

    [Fact]
    public async Task The_description_text_matches()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.FilterFuzzy = false;

        editor.FilterText = "RUN PACE";

        editor.FilterMatches.Single().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task Type_deprecated_and_errors_filters_combine_with_the_text()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.FilterType = "number";
        editor.FilterMatchCount.ShouldBe(6);
        editor.FilterMatches.ShouldAllBe(n => !n.IsGroup);

        editor.FilterText = "hud";
        editor.FilterMatches.Select(n => n.Path).ShouldBe(["Hud.Scale", "Hud.Broken"], ignoreOrder: true);

        editor.FilterText = string.Empty;
        editor.FilterType = null;
        editor.FilterDeprecated = true;
        editor.FilterMatches.Single().Path.ShouldBe("Enemy.Boss.Health");

        editor.FilterDeprecated = false;
        editor.FilterHasErrors = true;
        editor.FilterMatches.Single().Path.ShouldBe("Hud.Broken");
        Visible(editor).ShouldBe(["Hud", "Hud.Broken"]);
    }

    [Fact]
    public async Task Clearing_the_filter_restores_the_expansion_from_before_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Roots[1].IsExpanded = true;
        var before = Visible(editor);

        editor.FilterText = "health";
        editor.Roots[0].IsExpanded.ShouldBeTrue();

        editor.ClearFilter();

        editor.IsFilterActive.ShouldBeFalse();
        editor.FilterText.ShouldBe(string.Empty);
        editor.FilterMatchCount.ShouldBe(0);
        editor.FilterMatches.ShouldBeEmpty();
        editor.Roots[0].IsExpanded.ShouldBeFalse();
        Visible(editor).ShouldBe(before);
        editor.VisibleNodes.ShouldAllBe(n => !n.IsFilterMatch);
    }

    [Fact]
    public async Task A_node_selected_while_filtering_stays_shown_when_the_filter_clears()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.FilterText = "health";
        editor.Select("Enemy.Boss.Health");

        editor.ClearFilter();

        Visible(editor).ShouldContain("Enemy.Boss.Health");
    }

    [Fact]
    public async Task The_filter_follows_edits()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.FilterText = "range";
        editor.FilterMatchCount.ShouldBe(0);
        editor.Select("Enemy");

        editor.AddToken("Range", "number", "300", null).ShouldBeTrue(editor.EditMessage);

        editor.FilterMatches.Single().Path.ShouldBe("Enemy.Range");
        Visible(editor).ShouldBe(["Enemy", "Enemy.Range"]);
    }

    [Fact]
    public async Task Filter_changes_raise_PropertyChanged()
    {
        var editor = await Editors.OpenAsync(Game);
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.FilterText = "speed";

        changed.ShouldContain(nameof(EditorViewModel.FilterText));
        changed.ShouldContain(nameof(EditorViewModel.IsFilterActive));
        changed.ShouldContain(nameof(EditorViewModel.FilterMatchCount));
        changed.ShouldContain(nameof(EditorViewModel.FilterMatches));
        changed.ShouldContain(nameof(EditorViewModel.VisibleNodes));
    }

    [Fact]
    public async Task Groups_count_every_token_inside_them()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Roots[0].TokenCount.ShouldBe(4);
        editor.Roots[0].Children[2].TokenCount.ShouldBe(2);
        editor.Roots[1].TokenCount.ShouldBe(3);
        editor.Roots[2].TokenCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetTypesInUse_lists_the_token_types_sorted()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.GetTypesInUse().ShouldBe(["color", "dimension", "number"]);
    }
}

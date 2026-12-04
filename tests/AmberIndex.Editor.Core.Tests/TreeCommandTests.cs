using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>Expand all, collapse all, revealing a path, and the copy helpers of the selected token.</summary>
public sealed class TreeCommandTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Boss": { "Health": { "$value": 900 } }
          },
          "Hud": { "Scale": { "$type": "number", "$value": "{Enemy.Speed}" } },
          "color": { "accent": { "$root": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } } } }
        }
        """;

    private static string[] Visible(EditorViewModel editor) => editor.VisibleNodes.Select(n => n.Path).ToArray();

    [Fact]
    public async Task ExpandAll_shows_every_node_and_CollapseAll_only_the_top_level()
    {
        var editor = await Editors.OpenAsync(Game);
        var changes = 0;
        editor.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(EditorViewModel.VisibleNodes) ? 1 : 0;

        editor.ExpandAll();

        Visible(editor).ShouldBe(["Enemy", "Enemy.Speed", "Enemy.Boss", "Enemy.Boss.Health", "Hud", "Hud.Scale", "color", "color.accent", "color.accent.$root"]);
        changes.ShouldBe(1);

        editor.CollapseAll();

        Visible(editor).ShouldBe(["Enemy", "Hud", "color"]);
        changes.ShouldBe(2);
    }

    [Fact]
    public async Task Reveal_expands_the_groups_above_a_path_and_selects_it()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Reveal("Enemy.Boss.Health").ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Boss.Health");
        Visible(editor).ShouldContain("Enemy.Boss.Health");
        editor.Reveal("Enemy.Nowhere").ShouldBeFalse();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Boss.Health");
    }

    [Fact]
    public async Task Reveal_clears_a_filter_that_hides_the_path()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.FilterText = "scale";

        editor.Reveal("Enemy.Speed").ShouldBeTrue();

        editor.IsFilterActive.ShouldBeFalse();
        Visible(editor).ShouldContain("Enemy.Speed");

        editor.FilterText = "speed";
        editor.Reveal("Enemy.Speed").ShouldBeTrue();
        editor.IsFilterActive.ShouldBeTrue();
    }

    [Fact]
    public async Task The_copy_helpers_give_the_path_the_alias_form_and_the_value_as_written()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Hud.Scale");
        var details = editor.Details.ShouldNotBeNull();
        details.Path.ShouldBe("Hud.Scale");
        details.AliasReference.ShouldBe("{Hud.Scale}");
        details.ValueJson.ShouldBe("\"{Enemy.Speed}\"");

        editor.Select("color.accent.$root");
        editor.Details.ShouldNotBeNull().AliasReference.ShouldBe("{color.accent.$root}");
        editor.Details.ValueJson.ShouldBe("""{ "colorSpace": "srgb", "components": [1, 0, 0] }""");

        editor.Select("Enemy");
        editor.Details.ShouldNotBeNull().AliasReference.ShouldBeNull();
        editor.Details.ValueJson.ShouldBeNull();
    }
}

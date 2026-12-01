using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F04.1, F04.4: the group tree, built from the token set's listing in document order, and its expansion.</summary>
public sealed class TreeTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Boss": {
              "Health": { "$value": 900 },
              "Hp": { "$value": "{Enemy.Speed}" }
            }
          },
          "color": {
            "accent": {
              "$root": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } }
            }
          },
          "empty": {}
        }
        """;

    [Fact]
    public async Task The_tree_holds_every_group_and_token_in_document_order()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Roots.Select(n => n.Name).ShouldBe(["Enemy", "color", "empty"]);
        var enemy = editor.Roots[0];
        enemy.Children.Select(n => n.Path).ShouldBe(["Enemy.Speed", "Enemy.Boss"]);
        enemy.Children[1].Children.Select(n => n.Path).ShouldBe(["Enemy.Boss.Health", "Enemy.Boss.Hp"]);
        editor.Roots[1].Children.ShouldHaveSingleItem().Children.ShouldHaveSingleItem().Path.ShouldBe("color.accent.$root");
    }

    [Fact]
    public async Task Each_node_knows_its_name_depth_parent_and_whether_it_is_a_group()
    {
        var editor = await Editors.OpenAsync(Game);

        var boss = editor.Roots[0].Children[1];
        boss.Name.ShouldBe("Boss");
        boss.Depth.ShouldBe(1);
        boss.IsGroup.ShouldBeTrue();
        boss.Parent.ShouldBeSameAs(editor.Roots[0]);
        var health = boss.Children[0];
        health.Name.ShouldBe("Health");
        health.Depth.ShouldBe(2);
        health.IsGroup.ShouldBeFalse();
        health.Type.ShouldBe("number");
        editor.Roots[0].Parent.ShouldBeNull();
        editor.Roots[0].Depth.ShouldBe(0);
    }

    [Fact]
    public async Task An_empty_group_is_a_node_with_no_children()
    {
        var editor = await Editors.OpenAsync(Game);

        var empty = editor.Roots[2];
        empty.IsGroup.ShouldBeTrue();
        empty.Children.ShouldBeEmpty();
    }

    [Fact]
    public async Task Groups_start_collapsed_so_only_the_top_level_is_visible()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.VisibleNodes.Select(n => n.Path).ShouldBe(["Enemy", "color", "empty"]);
        editor.Roots.ShouldAllBe(n => !n.IsExpanded);
    }

    [Fact]
    public async Task Expanding_a_group_shows_its_children_after_it_and_collapsing_hides_every_descendant()
    {
        var editor = await Editors.OpenAsync(Game);
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var enemy = editor.Roots[0];

        enemy.IsExpanded = true;
        enemy.Children[1].IsExpanded = true;

        editor.VisibleNodes.Select(n => n.Path).ShouldBe(["Enemy", "Enemy.Speed", "Enemy.Boss", "Enemy.Boss.Health", "Enemy.Boss.Hp", "color", "empty"]);
        changed.ShouldBe([nameof(EditorViewModel.VisibleNodes), nameof(EditorViewModel.VisibleNodes)]);

        enemy.IsExpanded = false;

        editor.VisibleNodes.Select(n => n.Path).ShouldBe(["Enemy", "color", "empty"]);
        enemy.Children[1].IsExpanded.ShouldBeTrue();
    }

    [Fact]
    public async Task Expanding_raises_PropertyChanged_on_the_node_only_when_the_state_changes()
    {
        var editor = await Editors.OpenAsync(Game);
        var enemy = editor.Roots[0];
        var changed = new List<string?>();
        enemy.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        enemy.IsExpanded = true;
        enemy.IsExpanded = true;

        changed.ShouldBe([nameof(TokenNodeViewModel.IsExpanded)]);
    }

    [Fact]
    public async Task Tokens_inherited_through_extends_are_in_the_tree_and_marked_inherited()
    {
        const string Json = """
            {
              "base": { "$type": "number", "a": { "$value": 1 } },
              "derived": { "$extends": "{base}", "b": { "$value": 2 } }
            }
            """;

        var editor = await Editors.OpenAsync(Json);

        var derived = editor.Roots[1];
        derived.Children.Select(n => (n.Path, n.IsInherited)).ShouldBe([("derived.b", false), ("derived.a", true)]);
    }

    [Fact]
    public async Task A_token_in_error_is_marked_in_the_tree()
    {
        const string Json = """{ "a": { "$type": "number", "$value": "{missing}" }, "b": { "$type": "number", "$value": 1 } }""";

        var editor = await Editors.OpenAsync(Json);

        editor.Roots.Select(n => (n.Path, n.IsInError)).ShouldBe([("a", true), ("b", false)]);
    }

    [Fact]
    public async Task A_file_that_could_not_be_read_has_an_empty_tree()
    {
        var editor = await Editors.OpenAsync("{ \"a\": ");

        editor.Roots.ShouldBeEmpty();
        editor.VisibleNodes.ShouldBeEmpty();
    }

    [Fact]
    public void Before_any_file_is_open_the_tree_is_empty()
    {
        var editor = new EditorViewModel(new FakeFileAccess());

        editor.Roots.ShouldBeEmpty();
        editor.VisibleNodes.ShouldBeEmpty();
        editor.SelectedNode.ShouldBeNull();
        editor.Details.ShouldBeNull();
    }

    [Fact]
    public async Task Opening_another_file_replaces_the_tree_and_clears_the_selection()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", """{ "x": { "$type": "number", "$value": 1 } }"""));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed").ShouldBeTrue();

        await editor.OpenAsync(TestContext.Current.CancellationToken);

        editor.Roots.ShouldHaveSingleItem().Path.ShouldBe("x");
        editor.SelectedNode.ShouldBeNull();
        editor.Details.ShouldBeNull();
    }
}

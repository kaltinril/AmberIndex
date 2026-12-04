using System;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// Metadata and structure edits on the selection, each through the library's own edit, byte for byte: description,
/// type, deprecation, alias, move and duplicate; a refused edit shows the library's error and changes nothing.
/// </summary>
public sealed class MetadataEditTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Hp": { "$value": "{Enemy.Speed}", "$description": "Hit points" },
            "Elite": {
              "Boost": { "$value": 2 }
            }
          },
          "Hud": {
            "$type": "number",
            "Scale": { "$value": 1 }
          },
          "Gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" }, "$deprecated": "Use Hud.Scale" },
          "Lift": { "$type": "shadow", "$value": { "color": "{Tint}", "offsetX": "{Gap}", "offsetY": "{Gap}", "blur": "{Gap}", "spread": "{Gap}" } },
          "Tint": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } }
        }
        """;

    private static TokenDocument Expected(Func<TokenSet, TokenDocument, TokenEditResult> edit)
    {
        var document = TokenDocument.Load(Game);
        var set = new TokenSet();
        set.AddLayer(document);
        edit(set, document).Applied.ShouldBeTrue();
        return document;
    }

    [Fact]
    public async Task SetDescription_gives_the_library_s_bytes_and_null_removes_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.SetDescription("How fast it runs").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected((_, d) => d.SetDescription("Enemy.Speed", "How fast it runs")).ToUtf8Bytes());
        editor.Details.ShouldNotBeNull().Description.ShouldBe("How fast it runs");
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");

        editor.SetDescription(null).ShouldBeTrue();
        editor.Document.ToString().ShouldBe(Game);
        editor.SetDescription("x").ShouldBeTrue();
        editor.SetDescription(string.Empty).ShouldBeTrue();
        editor.Document.ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task SetType_writes_or_clears_the_own_type_and_a_refusal_shows_the_library_s_error()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Hud.Scale");

        editor.SetType("number").ShouldBeTrue(editor.EditMessage);
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected((_, d) => d.SetType("Hud.Scale", "number")).ToUtf8Bytes());
        editor.SetType(null).ShouldBeTrue();
        editor.Document.ToString().ShouldBe(Game);

        editor.SetType("color").ShouldBeFalse();
        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task SetDeprecated_marks_and_unmarks_with_or_without_a_reason()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.SetDeprecated(true, "Use Hud.Scale").ShouldBeTrue(editor.EditMessage);
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected((_, d) => d.SetDeprecated("Enemy.Speed", true, "Use Hud.Scale")).ToUtf8Bytes());
        editor.Details.ShouldNotBeNull().IsDeprecated.ShouldBeTrue();
        editor.Details.DeprecationReason.ShouldBe("Use Hud.Scale");
        editor.SelectedNode.ShouldNotBeNull().IsDeprecated.ShouldBeTrue();

        editor.SetDeprecated(true, null).ShouldBeTrue();
        editor.Details.ShouldNotBeNull().DeprecationReason.ShouldBeNull();
        editor.Details.IsDeprecated.ShouldBeTrue();

        // A reason with false is dropped: false removes $deprecated whatever the reason.
        editor.SetDeprecated(false, "ignored").ShouldBeTrue();
        editor.Document.ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task SetAlias_writes_the_alias_and_a_refused_one_shows_the_library_s_error()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Hud.Scale");

        editor.SetAlias("Enemy.Speed").ShouldBeTrue(editor.EditMessage);
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected((_, d) => d.SetAlias("Hud.Scale", "Enemy.Speed")).ToUtf8Bytes());
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{Enemy.Speed}");

        var aliased = editor.Document.ToUtf8Bytes();
        editor.SetAlias("Hud.Scale").ShouldBeFalse();
        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.CircularAlias);
        editor.SetAlias("Nowhere").ShouldBeFalse();
        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ToUtf8Bytes().ShouldBe(aliased);

        // Gap has its own dimension type, so it may not alias a color.
        editor.Select("Gap");
        editor.SetAlias("Tint").ShouldBeFalse();
        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.TypeMismatch);
        editor.Document.ToUtf8Bytes().ShouldBe(aliased);
    }

    [Fact]
    public async Task Moving_a_token_rewrites_its_aliases_through_TokenSet_Move_and_selects_it_in_its_new_group()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.MoveSelected("Hud").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected((s, _) => s.Move("Enemy.Speed", "Hud")).ToUtf8Bytes());
        editor.Document.ToString().ShouldContain("\"{Hud.Speed}\"", Case.Sensitive);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Hud.Speed");
        editor.SelectedNode.Parent.ShouldNotBeNull().IsExpanded.ShouldBeTrue();
    }

    [Fact]
    public async Task Moving_to_the_empty_path_moves_to_the_top_level_and_a_group_keeps_its_expansion()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Elite.Boost");
        editor.Select("Enemy.Elite");

        editor.MoveSelected(string.Empty).ShouldBeFalse("Boost has no type at the top level");
        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingType);

        editor.Select("Gap");
        editor.MoveSelected("Hud").ShouldBeTrue(editor.EditMessage);
        editor.MoveSelected(string.Empty).ShouldBeTrue(editor.EditMessage);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Gap");
        editor.Roots.Last().Path.ShouldBe("Gap");
    }

    [Fact]
    public async Task A_moved_group_stays_expanded_under_its_new_path()
    {
        const string Json = """{ "a": { "$type": "number", "g": { "x": { "$value": 1 } } }, "b": { "$type": "number" } }""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("a.g.x");
        editor.Select("a.g");

        editor.MoveSelected("b").ShouldBeTrue(editor.EditMessage);

        var moved = editor.SelectedNode.ShouldNotBeNull();
        moved.Path.ShouldBe("b.g");
        moved.IsExpanded.ShouldBeTrue();
    }

    [Fact]
    public async Task GetMoveTargets_lists_the_top_level_and_every_group_except_the_selection_its_groups_and_its_parent()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Elite");

        editor.GetMoveTargets().ShouldBe([string.Empty, "Hud"]);

        editor.Select("Gap");
        editor.GetMoveTargets().ShouldBe(["Enemy", "Enemy.Elite", "Hud"]);
    }

    [Fact]
    public async Task Duplicating_a_token_gives_the_library_s_Duplicate_bytes_and_selects_the_copy()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Hp");

        editor.DuplicateSelected().ShouldBeTrue(editor.EditMessage);

        var expected = Expected((_, d) => d.Duplicate("Enemy.Hp", "Hp copy"));
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Hp copy");
        editor.Roots[0].Children.Select(n => n.Name).ShouldBe(["Speed", "Hp", "Hp copy", "Elite"]);
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{Enemy.Speed}");
    }

    [Fact]
    public async Task Duplicating_again_numbers_the_copies()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.DuplicateSelected().ShouldBeTrue(editor.EditMessage);
        editor.Select("Enemy.Speed");
        editor.DuplicateSelected().ShouldBeTrue(editor.EditMessage);

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed copy 2");
        editor.Roots[0].Children.Select(n => n.Name).ShouldBe(["Speed", "Speed copy 2", "Speed copy", "Hp", "Elite"]);
    }

    [Fact]
    public async Task Duplicating_keeps_the_whole_text_extensions_unknown_members_and_comments_included()
    {
        const string Json = """
            {
              "Gap": {
                "$type": "dimension",
                "$value": { "value": 4.0, "unit": "px" }, // tight
                "$deprecated": "Use Hud.Scale",
                "$extensions": { "com.example.tool": { "locked": true } },
                "$vendor": 1
              }
            }
            """;
        var editor = await Editors.OpenAsync(Json);
        editor.Select("Gap");

        editor.DuplicateSelected().ShouldBeTrue(editor.EditMessage);

        var copy = """
              "Gap copy": {
                "$type": "dimension",
                "$value": { "value": 4.0, "unit": "px" }, // tight
                "$deprecated": "Use Hud.Scale",
                "$extensions": { "com.example.tool": { "locked": true } },
                "$vendor": 1
              }
            """;
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json.Replace("\n}", ",\n" + copy + "\n}", StringComparison.Ordinal));
        editor.Details.ShouldNotBeNull().DeprecationReason.ShouldBe("Use Hud.Scale");
        editor.Details.Extensions.ShouldBe("""{ "com.example.tool": { "locked": true } }""");
        editor.UndoDescription.ShouldBe("Undo duplicate Gap");
        editor.Undo().ShouldBeTrue();
        editor.Document.ToString().ShouldBe(Json);
    }

    [Fact]
    public async Task A_refused_duplicate_shows_the_library_s_error_and_changes_nothing()
    {
        const string Json = """{ "a": { "$type": "number", "$value": "{nowhere}" } }""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("a");

        editor.DuplicateSelected().ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json);
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Duplicating_a_token_that_exists_only_through_extends_is_refused_with_a_message()
    {
        const string Json = """{ "base": { "$type": "number", "a": { "$value": 1 } }, "derived": { "$extends": "{base}" } }""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("derived.a");

        editor.DuplicateSelected().ShouldBeFalse();

        editor.EditMessage.ShouldNotBeNull().ShouldContain("$extends", Case.Sensitive);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json);
    }

    [Fact]
    public async Task Duplicating_a_group_copies_its_tokens_groups_and_metadata_right_after_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy");

        editor.DuplicateSelected().ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected((_, d) => d.Duplicate("Enemy", "Enemy copy")).ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy copy");
        editor.Roots.Select(n => n.Path).ShouldBe(["Enemy", "Enemy copy", "Hud", "Gap", "Lift", "Tint"]);
        var copy = editor.Roots[1];
        copy.Type.ShouldBe("number");
        copy.Children.Select(n => n.Name).ShouldBe(["Speed", "Hp", "Elite"]);
        copy.Children[2].Children.Single().Path.ShouldBe("Enemy copy.Elite.Boost");
        editor.Select("Enemy copy.Hp");
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{Enemy.Speed}");
        editor.Details.Description.ShouldBe("Hit points");
        editor.Errors.ShouldBeEmpty();

        editor.Undo().ShouldBeTrue();
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task Renaming_rewrites_aliases_inside_composite_values()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Gap");

        editor.RenameSelected("Space").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToString().ShouldNotContain("{Gap}", Case.Sensitive);
        editor.Document.ToString().ShouldContain("\"offsetX\": \"{Space}\"", Case.Sensitive);
    }

    [Fact]
    public async Task Metadata_and_structure_edits_with_nothing_selected_throw()
    {
        var editor = await Editors.OpenAsync(Game);

        Should.Throw<InvalidOperationException>(() => editor.SetDescription("x"));
        Should.Throw<InvalidOperationException>(() => editor.SetType("number"));
        Should.Throw<InvalidOperationException>(() => editor.SetDeprecated(true, null));
        Should.Throw<InvalidOperationException>(() => editor.SetAlias("Hud.Scale"));
        Should.Throw<InvalidOperationException>(() => editor.MoveSelected("Hud"));
        Should.Throw<InvalidOperationException>(() => editor.DuplicateSelected());
        editor.Select("Hud.Scale");
        Should.Throw<ArgumentNullException>(() => editor.SetAlias(null!)).ParamName.ShouldBe("targetPath");
        Should.Throw<ArgumentNullException>(() => editor.MoveSelected(null!)).ParamName.ShouldBe("newParentPath");
    }
}

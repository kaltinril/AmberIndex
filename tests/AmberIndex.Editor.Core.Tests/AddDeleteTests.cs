using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F21.2: adding a token or group under the selected group and deleting the selected token or group go through the
/// library's <c>AddToken</c>, <c>AddGroup</c> and <c>Delete</c>, byte for byte; a refused edit shows the library's error
/// and changes nothing.
/// </summary>
public sealed class AddDeleteTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Hp": { "$value": "{Enemy.Speed}" },
            "Armor": { "$value": 3 }
          },
          "Hud": {
            "$type": "number",
            "Scale": { "$value": 1 }
          },
          "Gap": { "$type": "number", "$value": 4 }
        }
        """;

    [Fact]
    public async Task Adding_a_token_under_the_selected_group_gives_AddToken_s_bytes_and_selects_it()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.AddToken("Enemy.Range", "number", "300", "How far it sees").Applied.ShouldBeTrue();
        editor.Select("Enemy");

        editor.AddToken("Range", "number", "300", "How far it sees").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Range");
        editor.Details.ShouldNotBeNull().Description.ShouldBe("How far it sees");
        editor.Details.Value.ShouldBe("300");
        editor.IsDirty.ShouldBeTrue();
        editor.EditMessage.ShouldBeNull();
    }

    [Fact]
    public async Task New_tokens_and_groups_go_into_the_selected_group_the_selected_token_s_group_or_the_root()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", Game));
        editor.AddParent.ShouldBeNull();
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        editor.AddParent.ShouldBe(string.Empty);
        editor.Select("Enemy");
        editor.AddParent.ShouldBe("Enemy");
        editor.Select("Enemy.Speed");
        editor.AddParent.ShouldBe("Enemy");
        editor.Select("Gap");
        editor.AddParent.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Adding_a_token_with_a_token_selected_adds_it_to_that_token_s_group()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.AddToken("Hud.Opacity", null, "0.5", null).Applied.ShouldBeTrue();
        editor.Select("Hud.Scale");

        editor.AddToken("Opacity", string.Empty, "0.5", string.Empty).ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Hud.Opacity");
    }

    [Fact]
    public async Task Adding_a_token_with_nothing_selected_adds_it_to_the_root_group()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.AddToken("Margin", "number", "8", null).Applied.ShouldBeTrue();

        editor.AddToken("Margin", "number", "8", null).ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Margin");
    }

    [Fact]
    public async Task A_typed_alias_is_added_as_the_JSON_string_of_the_alias()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.AddToken("Enemy.Chase", null, "\"{Enemy.Speed}\"", null).Applied.ShouldBeTrue();
        editor.Select("Enemy");

        editor.AddToken("Chase", null, " {Enemy.Speed} ", null).ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{Enemy.Speed}");
        editor.Details.Value.ShouldBe("120");
    }

    [Fact]
    public async Task Adding_a_group_gives_AddGroup_s_bytes_and_shows_and_selects_the_empty_group()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.AddGroup("Enemy.Elite").Applied.ShouldBeTrue();
        editor.Select("Enemy.Armor");

        editor.AddGroup("Elite").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        var selected = editor.SelectedNode.ShouldNotBeNull();
        selected.Path.ShouldBe("Enemy.Elite");
        selected.IsGroup.ShouldBeTrue();
        editor.VisibleNodes.ShouldContain(selected);
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task A_new_file_built_from_groups_and_tokens_gives_the_library_s_bytes()
    {
        var editor = new EditorViewModel(new FakeFileAccess());
        await editor.NewAsync(TestContext.Current.CancellationToken);
        var expected = TokenDocument.Create();
        expected.AddGroup("Enemy").Applied.ShouldBeTrue();
        expected.AddToken("Enemy.Speed", "number", "120", null).Applied.ShouldBeTrue();
        expected.AddToken("Enemy.Hp", null, "\"{Enemy.Speed}\"", "Tracks speed").Applied.ShouldBeTrue();

        editor.AddGroup("Enemy").ShouldBeTrue(editor.EditMessage);
        editor.AddToken("Speed", "number", "120", null).ShouldBeTrue(editor.EditMessage);
        editor.AddToken("Hp", null, "{Enemy.Speed}", "Tracks speed").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.Errors.ShouldBeEmpty();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Hp");
    }

    [Theory]
    [InlineData("Speed", "number", "1", TokenErrorKind.DuplicateKey)]
    [InlineData("Chase", null, "{Enemy.Nowhere}", TokenErrorKind.MissingAliasTarget)]
    [InlineData("Range", "number", "{ \"a\": ", TokenErrorKind.MalformedJson)]
    [InlineData("Chase", null, "{Enemy.Spee\\u0064}", TokenErrorKind.MalformedJson)]
    [InlineData("$bad", "number", "1", TokenErrorKind.InvalidName)]
    [InlineData("", "number", "1", TokenErrorKind.InvalidName)]
    public async Task A_refused_token_add_shows_the_library_s_error_and_changes_nothing(string name, string? type, string value, TokenErrorKind kind)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy");
        var roots = editor.Roots;
        var details = editor.Details;

        editor.AddToken(name, type, value, null).ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(kind);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
        editor.IsDirty.ShouldBeFalse();
        editor.Roots.ShouldBeSameAs(roots);
        editor.Details.ShouldBeSameAs(details);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy");
    }

    [Fact]
    public async Task A_refused_group_add_shows_the_library_s_error_and_changes_nothing()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Gap");

        editor.AddGroup("Hud").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.DuplicateKey);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Gap");
    }

    [Fact]
    public async Task A_refused_add_raises_PropertyChanged_only_for_the_edit_error()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.AddToken("Speed", "number", "1", null);

        changed.ShouldBe([nameof(EditorViewModel.EditError), nameof(EditorViewModel.EditMessage)], ignoreOrder: true);
    }

    [Fact]
    public async Task Deleting_tokens_gives_Delete_s_bytes_and_selects_the_one_before_or_the_group()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.Delete("Hud.Scale").Applied.ShouldBeTrue();
        expected.Delete("Enemy.Armor").Applied.ShouldBeTrue();
        editor.Select("Hud.Scale");
        editor.DeleteSelected().ShouldBeTrue(editor.EditMessage);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Hud");
        editor.Select("Enemy.Armor");

        editor.DeleteSelected().ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Hp");
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task Deleting_a_token_selects_the_one_after_it_in_its_group()
    {
        const string Json = """{ "a": { "$type": "number", "x": { "$value": 1 }, "y": { "$value": 2 }, "z": { "$value": 3 } } }""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("a.y");

        editor.DeleteSelected().ShouldBeTrue(editor.EditMessage);

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("a.z");
    }

    [Fact]
    public async Task Deleting_a_group_gives_Delete_s_bytes_and_selects_its_neighbour()
    {
        var editor = await Editors.OpenAsync(Game.Replace("\"{Enemy.Speed}\"", "5", StringComparison.Ordinal));
        var expected = TokenDocument.Load(Game.Replace("\"{Enemy.Speed}\"", "5", StringComparison.Ordinal));
        expected.Delete("Enemy").Applied.ShouldBeTrue();
        editor.Select("Enemy");

        editor.DeleteSelected().ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Hud");
        editor.Roots.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Deleting_the_only_item_of_the_file_leaves_nothing_selected()
    {
        var editor = new EditorViewModel(new FakeFileAccess());
        await editor.NewAsync(TestContext.Current.CancellationToken);
        editor.AddGroup("Enemy").ShouldBeTrue(editor.EditMessage);

        editor.DeleteSelected().ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(TokenDocument.Create().ToUtf8Bytes());
        editor.SelectedNode.ShouldBeNull();
        editor.Roots.ShouldBeEmpty();
    }

    [Fact]
    public async Task Deleting_a_referenced_token_shows_the_library_s_error_and_changes_nothing()
    {
        var editor = await Editors.OpenAsync(Game);
        TokenDocument.Load(Game).Delete("Enemy.Speed").Error.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        editor.Select("Enemy.Speed");
        var roots = editor.Roots;

        editor.DeleteSelected().ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
        editor.IsDirty.ShouldBeFalse();
        editor.Roots.ShouldBeSameAs(roots);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task Deleting_an_inherited_token_shows_the_library_s_error_and_changes_nothing()
    {
        const string Json = """{ "base": { "$type": "number", "a": { "$value": 1 } }, "derived": { "$extends": "{base}" } }""";
        var editor = await Editors.OpenAsync(Json);
        var expected = TokenDocument.Load(Json).Delete("derived.a");
        expected.Applied.ShouldBeFalse();
        editor.Select("derived.a");

        editor.DeleteSelected().ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(expected.Error.ShouldNotBeNull().Kind);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json);
    }

    [Fact]
    public async Task Adding_with_no_file_open_or_deleting_with_nothing_selected_throws()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", Game));
        Should.Throw<InvalidOperationException>(() => editor.AddToken("a", "number", "1", null));
        Should.Throw<InvalidOperationException>(() => editor.AddGroup("a"));
        Should.Throw<InvalidOperationException>(() => editor.DeleteSelected());

        await editor.OpenAsync(TestContext.Current.CancellationToken);
        Should.Throw<InvalidOperationException>(() => editor.DeleteSelected());
    }

    [Fact]
    public async Task Null_arguments_throw()
    {
        var editor = await Editors.OpenAsync(Game);

        Should.Throw<ArgumentNullException>(() => editor.AddToken(null!, null, "1", null)).ParamName.ShouldBe("name");
        Should.Throw<ArgumentNullException>(() => editor.AddToken("a", null, null!, null)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => editor.AddGroup(null!)).ParamName.ShouldBe("name");
    }
}

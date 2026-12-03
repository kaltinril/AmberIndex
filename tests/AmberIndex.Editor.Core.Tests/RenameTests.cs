using System;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F21.3: renaming the selected token or group goes through the library's <c>TokenSet.Rename</c>, byte for byte, with
/// every reference rewritten by the library; a refused rename shows the library's error and changes nothing.
/// </summary>
public sealed class RenameTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Hp": { "$value": "{Enemy.Speed}" },
            "Elite": { "Boost": { "$value": 2 } }
          },
          "Chase": { "$type": "number", "$value": "{Enemy.Speed}" },
          "Ref": { "$type": "number", "$value": { "$ref": "#/Enemy/Elite/Boost/$value" } }
        }
        """;

    private static byte[] Renamed(string json, string path, string newName)
    {
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        set.AddLayer(document);
        set.Rename(path, newName).Applied.ShouldBeTrue();
        return document.ToUtf8Bytes();
    }

    [Fact]
    public async Task Renaming_a_token_gives_TokenSet_Rename_s_bytes_with_its_aliases_rewritten_and_selects_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.RenameSelected("Pace").ShouldBeTrue(editor.EditMessage);

        var document = editor.Document.ShouldNotBeNull();
        document.ToUtf8Bytes().ShouldBe(Renamed(Game, "Enemy.Speed", "Pace"));
        document.ToString().ShouldNotContain("{Enemy.Speed}", Case.Sensitive);
        document.ToString().ShouldContain("\"{Enemy.Pace}\"", Case.Sensitive);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");
        editor.Errors.ShouldBeEmpty();
        editor.IsDirty.ShouldBeTrue();
        editor.EditMessage.ShouldBeNull();
    }

    [Fact]
    public async Task Renaming_a_group_rewrites_the_references_inside_it_and_keeps_it_and_its_groups_expanded()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Elite.Boost");
        editor.Select("Enemy");

        editor.RenameSelected("Foe").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Renamed(Game, "Enemy", "Foe"));
        editor.Document.ToString().ShouldContain("#/Foe/Elite/Boost/$value", Case.Sensitive);
        var selected = editor.SelectedNode.ShouldNotBeNull();
        selected.Path.ShouldBe("Foe");
        selected.IsExpanded.ShouldBeTrue();
        selected.Children[2].Path.ShouldBe("Foe.Elite");
        selected.Children[2].IsExpanded.ShouldBeTrue();
        editor.Select("Chase");
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{Foe.Speed}");
    }

    [Theory]
    [InlineData("Hp", TokenErrorKind.DuplicateKey)]
    [InlineData("a.b", TokenErrorKind.InvalidName)]
    [InlineData("$bad", TokenErrorKind.InvalidName)]
    [InlineData("{x}", TokenErrorKind.InvalidName)]
    [InlineData("", TokenErrorKind.InvalidName)]
    public async Task A_refused_rename_shows_the_library_s_error_and_changes_nothing(string newName, TokenErrorKind kind)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var roots = editor.Roots;
        var details = editor.Details;

        editor.RenameSelected(newName).ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(kind);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
        editor.IsDirty.ShouldBeFalse();
        editor.Roots.ShouldBeSameAs(roots);
        editor.Details.ShouldBeSameAs(details);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task Renaming_an_inherited_token_shows_the_library_s_error_and_changes_nothing()
    {
        const string Json = """{ "base": { "$type": "number", "a": { "$value": 1 } }, "derived": { "$extends": "{base}" } }""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("derived.a");

        editor.RenameSelected("b").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.PathNotFound);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json);
    }

    [Fact]
    public async Task Renaming_to_the_current_name_changes_nothing()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.RenameSelected("Speed").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.IsDirty.ShouldBeFalse();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task Renaming_with_nothing_selected_or_a_null_name_throws()
    {
        var editor = await Editors.OpenAsync(Game);
        Should.Throw<InvalidOperationException>(() => editor.RenameSelected("x"));

        editor.Select("Enemy");
        Should.Throw<ArgumentNullException>(() => editor.RenameSelected(null!)).ParamName.ShouldBe("newName");
    }
}

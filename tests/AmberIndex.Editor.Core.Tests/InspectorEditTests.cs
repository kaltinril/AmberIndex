using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// What the editor's inspector needs beyond the selection's edits: a typed value committed to the token it was edited
/// for after the selection moved on, detaching an alias into its resolved value, a token's own <c>$type</c>, and any
/// token's shown value for the alias picker.
/// </summary>
public sealed class InspectorEditTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Run": { "$value": "{Enemy.Speed}" },
            "Chase": { "$value": "{Enemy.Run}" },
            "Jump": { "$type": "number", "$value": 300 }
          },
          "color": {
            "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } },
            "link": { "$type": "color", "$value": "{color.accent}" }
          }
        }
        """;

    private static readonly TokenColor Red = new(TokenColorSpace.Srgb, 1, 0, 0);

    private static byte[] Expected(System.Func<TokenDocument, TokenEditResult> edit)
    {
        var document = TokenDocument.Load(Game);
        var set = new TokenSet();
        set.AddLayer(document);
        edit(document).Applied.ShouldBeTrue();
        return document.ToUtf8Bytes();
    }

    [Fact]
    public async Task A_typed_value_for_a_path_edits_that_token_and_keeps_the_selection()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Jump").ShouldBeTrue();

        editor.EditTypedValue("color.accent", Red).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected(document => document.SetValue("color.accent", Red)));
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Jump");
        editor.Details.ShouldNotBeNull().Path.ShouldBe("Enemy.Jump");
        editor.UndoDescription.ShouldBe("Undo edit color.accent");
    }

    [Fact]
    public async Task A_typed_value_for_a_path_that_is_gone_or_a_group_is_refused_with_a_message()
    {
        var editor = await Editors.OpenAsync(Game);
        var before = editor.Document.ShouldNotBeNull().ToUtf8Bytes();

        editor.EditTypedValue("Enemy.Missing", 3.0).ShouldBeFalse();
        editor.EditMessage.ShouldNotBeNull().ShouldContain("Enemy.Missing", Case.Sensitive);
        editor.EditTypedValue("Enemy", 3.0).ShouldBeFalse();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(before);
    }

    [Fact]
    public async Task A_typed_value_for_a_path_that_equals_its_alias_target_keeps_the_alias()
    {
        var editor = await Editors.OpenAsync(Game);
        var before = editor.Document.ShouldNotBeNull().ToUtf8Bytes();

        editor.EditTypedValue("Enemy.Run", 120.0).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(before);
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Detaching_an_alias_writes_the_value_it_resolves_to_as_one_undo_step()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Chase").ShouldBeTrue();
        var before = editor.Document.ShouldNotBeNull().ToUtf8Bytes();

        editor.DetachAlias().ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Expected(document => document.SetRawValue("Enemy.Chase", "120")));
        editor.Details.ShouldNotBeNull().IsAlias.ShouldBeFalse();
        editor.Details.ShouldNotBeNull().Value.ShouldBe("120");
        editor.UndoDescription.ShouldBe("Undo detach alias of Enemy.Chase");

        editor.Undo().ShouldBeTrue();
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(before);
    }

    [Fact]
    public async Task Detaching_a_color_alias_writes_the_target_s_value_as_written()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("color.link").ShouldBeTrue();

        editor.DetachAlias().ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(
            Expected(document => document.SetRawValue("color.link", """{ "colorSpace": "srgb", "components": [1, 0.5, 0] }""")));
    }

    [Fact]
    public async Task Detaching_a_value_that_is_not_an_alias_is_refused_and_changes_nothing()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed").ShouldBeTrue();
        var before = editor.Document.ShouldNotBeNull().ToUtf8Bytes();

        editor.DetachAlias().ShouldBeFalse();

        editor.EditMessage.ShouldNotBeNull();
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(before);
    }

    [Fact]
    public async Task A_token_s_own_type_is_known_apart_from_the_type_it_inherits()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Speed").ShouldBeTrue();
        editor.Details.ShouldNotBeNull().Type.ShouldBe("number");
        editor.Details.ShouldNotBeNull().OwnType.ShouldBeNull();

        editor.Select("Enemy.Jump").ShouldBeTrue();
        editor.Details.ShouldNotBeNull().OwnType.ShouldBe("number");

        editor.Select("Enemy").ShouldBeTrue();
        editor.Details.ShouldNotBeNull().OwnType.ShouldBe("number");
    }

    [Fact]
    public async Task The_shown_value_of_any_token_is_what_its_details_would_show()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.GetShownValue("Enemy.Chase").ShouldBe("120");
        editor.GetShownValue("color.accent").ShouldBe("""{ "colorSpace": "srgb", "components": [1, 0.5, 0] }""");
        editor.GetShownValue("Enemy").ShouldBeNull();
        editor.GetShownValue("Enemy.Missing").ShouldBeNull();
    }
}

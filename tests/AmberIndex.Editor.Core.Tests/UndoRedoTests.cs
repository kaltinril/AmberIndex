using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F19.1: undo and redo are exact to the byte for every edit the editor makes, value, metadata and structural; a new
/// edit clears redo, opening, starting or closing a file resets the history, and saving keeps it with
/// <see cref="EditorViewModel.IsDirty"/> comparing the document's bytes with the saved ones.
/// </summary>
public sealed class UndoRedoTests
{
    private const string Game = """
        {
          // Comments and trailing commas are kept by every edit and every undo.
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Hp": { "$value": "{Enemy.Speed}" },
            "Armor": { "$value": 3, },
          },
          "Hud": {
            "$type": "number",
            "Scale": { "$value": 1 }
          },
          "Gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } }
        }
        """;

    private static byte[] Bytes(EditorViewModel editor) => editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    [Fact]
    public async Task Ten_mixed_edits_then_ten_undos_give_the_original_bytes_and_ten_redos_reapply_them_exactly()
    {
        var editor = await Editors.OpenAsync(Game);
        var original = Bytes(editor);
        var states = new List<byte[]> { original };

        void Applied(bool applied)
        {
            applied.ShouldBeTrue(editor.EditMessage);
            states.Add(Bytes(editor));
        }

        editor.Select("Enemy.Speed");
        Applied(editor.EditValue("140"));
        Applied(editor.SetDescription("How fast it runs"));
        Applied(editor.RenameSelected("Pace"));
        Applied(editor.SetDeprecated(true, "Use Hud.Scale"));
        editor.Select("Gap");
        Applied(editor.EditTypedValue(new TokenDimension(8, TokenDimensionUnit.Rem)));
        editor.Select("Enemy");
        Applied(editor.AddToken("Range", "number", "300", null));
        Applied(editor.AddGroup("Elite"));
        editor.Select("Hud.Scale");
        Applied(editor.MoveSelected("Enemy"));
        Applied(editor.DuplicateSelected());
        editor.Select("Enemy.Armor");
        Applied(editor.DeleteSelected());
        states.Count.ShouldBe(11);

        for (var i = 10; i > 0; i--)
        {
            editor.CanUndo.ShouldBeTrue();
            editor.Undo().ShouldBeTrue();
            Bytes(editor).ShouldBe(states[i - 1], $"after undo to state {i - 1}");
        }

        editor.CanUndo.ShouldBeFalse();
        editor.Undo().ShouldBeFalse();
        Bytes(editor).ShouldBe(original);
        editor.IsDirty.ShouldBeFalse();
        editor.Errors.ShouldBeEmpty();

        for (var i = 1; i <= 10; i++)
        {
            editor.CanRedo.ShouldBeTrue();
            editor.Redo().ShouldBeTrue();
            Bytes(editor).ShouldBe(states[i], $"after redo to state {i}");
        }

        editor.CanRedo.ShouldBeFalse();
        editor.Redo().ShouldBeFalse();
        editor.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task Undo_and_redo_name_the_step_they_will_take()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.UndoDescription.ShouldBeNull();
        editor.RedoDescription.ShouldBeNull();
        editor.Select("Enemy.Speed");

        editor.RenameSelected("Pace").ShouldBeTrue();

        editor.UndoDescription.ShouldBe("Undo rename Enemy.Speed");
        editor.RedoDescription.ShouldBeNull();
        editor.Undo().ShouldBeTrue();
        editor.UndoDescription.ShouldBeNull();
        editor.RedoDescription.ShouldBe("Redo rename Enemy.Speed");
    }

    [Theory]
    [InlineData("value")]
    [InlineData("typed")]
    [InlineData("description")]
    [InlineData("type")]
    [InlineData("deprecated")]
    [InlineData("alias")]
    [InlineData("add token")]
    [InlineData("add group")]
    [InlineData("delete")]
    [InlineData("rename")]
    [InlineData("move")]
    [InlineData("duplicate")]
    public async Task Each_edit_kind_is_one_undo_step_with_a_description(string kind)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select(kind is "typed" ? "Gap" : kind is "alias" ? "Enemy.Armor" : kind is "add token" or "add group" ? "Hud" : "Hud.Scale");

        var applied = kind switch
        {
            "value" => editor.EditValue("2"),
            "typed" => editor.EditTypedValue(new TokenDimension(2, TokenDimensionUnit.Px)),
            "description" => editor.SetDescription("Scale of the HUD"),
            "type" => editor.SetType("number"),
            "deprecated" => editor.SetDeprecated(true, null),
            "alias" => editor.SetAlias("Enemy.Speed"),
            "add token" => editor.AddToken("Opacity", null, "0.5", null),
            "add group" => editor.AddGroup("Fonts"),
            "delete" => editor.DeleteSelected(),
            "rename" => editor.RenameSelected("Zoom"),
            "move" => editor.MoveSelected("Enemy"),
            _ => editor.DuplicateSelected(),
        };

        applied.ShouldBeTrue(editor.EditMessage);
        if (kind == "type")
        {
            // Hud.Scale already inherits number; writing its own $type still changes the text.
            Bytes(editor).ShouldNotBe(Encoding.UTF8.GetBytes(Game));
        }

        editor.UndoDescription.ShouldNotBeNull().ShouldStartWith("Undo ", Case.Sensitive);
        editor.Undo().ShouldBeTrue();
        Bytes(editor).ShouldBe(Encoding.UTF8.GetBytes(Game));
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Undo_restores_the_selection_from_before_the_edit_and_redo_the_one_after()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy");
        editor.AddToken("Range", "number", "300", null).ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Range");

        editor.Undo().ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy");

        editor.Redo().ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Range");
    }

    [Fact]
    public async Task A_new_edit_clears_redo()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();
        editor.Undo().ShouldBeTrue();
        editor.CanRedo.ShouldBeTrue();

        editor.EditValue("150").ShouldBeTrue();

        editor.CanRedo.ShouldBeFalse();
        editor.RedoDescription.ShouldBeNull();
    }

    [Fact]
    public async Task Refused_and_unchanged_edits_add_no_step()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue("120").ShouldBeTrue();
        editor.EditValue("fast").ShouldBeFalse();
        editor.RenameSelected("Hp").ShouldBeFalse();
        editor.SetDescription(null).ShouldBeTrue();

        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Undoing_back_to_the_saved_bytes_makes_the_file_clean_and_redoing_makes_it_dirty()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        editor.EditValue("150").ShouldBeTrue();
        editor.IsDirty.ShouldBeTrue();

        var dirty = new List<bool>();
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorViewModel.IsDirty))
            {
                dirty.Add(editor.IsDirty);
            }
        };

        editor.Undo().ShouldBeTrue();
        editor.IsDirty.ShouldBeFalse();
        editor.CanUndo.ShouldBeTrue("saving keeps the history");
        editor.Undo().ShouldBeTrue();
        editor.IsDirty.ShouldBeTrue();
        editor.Redo().ShouldBeTrue();
        editor.IsDirty.ShouldBeFalse();

        dirty.ShouldBe([false, true, false]);
    }

    [Fact]
    public async Task Editing_back_to_the_saved_text_makes_the_file_clean()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue("140").ShouldBeTrue();
        editor.EditValue("120").ShouldBeTrue();

        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Opening_starting_or_closing_a_file_resets_the_history()
    {
        var files = new FakeFileAccess().Returns("a.tokens.json", Game).Returns("b.tokens.json", Game);
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();
        editor.Undo().ShouldBeTrue();
        editor.EditValue("150").ShouldBeTrue();
        editor.Undo().ShouldBeTrue();
        editor.CanUndo.ShouldBeFalse();
        editor.CanRedo.ShouldBeTrue();

        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.CanRedo.ShouldBeFalse();

        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();
        (await editor.NewAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        editor.CanUndo.ShouldBeFalse();

        editor.AddGroup("Hud").ShouldBeTrue();
        (await editor.CloseAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        editor.CanUndo.ShouldBeFalse();
        editor.Undo().ShouldBeFalse();
    }

    [Fact]
    public async Task A_change_made_to_the_document_outside_the_editor_clears_the_history()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().SetValue("Hud.Scale", 2.0).Applied.ShouldBeTrue();

        editor.CanUndo.ShouldBeFalse();
        editor.Undo().ShouldBeFalse();
        editor.Document.ToString().ShouldContain("\"$value\": 2 }", Case.Sensitive);
    }

    [Fact]
    public async Task A_change_outside_the_editor_that_raises_no_event_still_stops_a_stale_undo()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("140").ShouldBeTrue();

        // A description is no resolved value, so the set raises no event for it.
        editor.Document.ShouldNotBeNull().SetDescription("Hud", "Heads-up display").Applied.ShouldBeTrue();
        var edited = Bytes(editor);

        editor.Undo().ShouldBeFalse();
        Bytes(editor).ShouldBe(edited);
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Undo_and_redo_raise_PropertyChanged_for_the_history()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.EditValue("140").ShouldBeTrue();
        changed.ShouldContain(nameof(EditorViewModel.CanUndo));
        changed.ShouldContain(nameof(EditorViewModel.UndoDescription));
        changed.Clear();

        editor.Undo().ShouldBeTrue();
        changed.ShouldContain(nameof(EditorViewModel.CanUndo));
        changed.ShouldContain(nameof(EditorViewModel.CanRedo));
        changed.ShouldContain(nameof(EditorViewModel.RedoDescription));
        changed.ShouldContain(nameof(EditorViewModel.Details));
    }

    [Fact]
    public async Task A_file_with_a_byte_order_mark_undoes_to_the_same_bytes()
    {
        var bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
        bytes.AddRange(Encoding.UTF8.GetBytes(Game.Replace("\n", "\r\n", System.StringComparison.Ordinal)));
        var original = bytes.ToArray();
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", original));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy");

        editor.DeleteSelected().ShouldBeTrue(editor.EditMessage);
        editor.Undo().ShouldBeTrue();

        Bytes(editor).ShouldBe(original);
        editor.IsDirty.ShouldBeFalse();
    }
}

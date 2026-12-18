using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F19.2: in a stack an edit to what is shown changes the layer that defines it, an add writes into the active layer, a
/// rename may change several, and one undo step covers every layer its edit changed, byte for byte.
/// </summary>
public sealed class LayerEditTests
{
    [Fact]
    public async Task A_value_edit_changes_only_the_defining_layer_whichever_is_active()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Hp");

        editor.EditValue("11").ShouldBeTrue();

        editor.Layers[0].Text().ShouldBe(Stacks.Base.Replace("\"$value\": 10,", "\"$value\": 11,"));
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
        editor.Layers.Select(l => l.IsDirty).ShouldBe([true, false]);
        editor.IsDirty.ShouldBeTrue();

        editor.ActiveLayer = editor.Layers[0];
        editor.Select("Enemy.Speed");
        editor.EditTypedValue(160.0).ShouldBeTrue();

        editor.Layers[1].Text().ShouldBe(Stacks.Hard.Replace("150", "160"));
        editor.Layers[0].Text().ShouldContain("120.0", Case.Sensitive);
    }

    [Fact]
    public async Task Type_description_deprecation_and_alias_edits_go_to_the_defining_layer()
    {
        var editor = await Stacks.OpenAsync();
        editor.ActiveLayer = editor.Layers[0];
        editor.Select("Enemy.Speed");
        editor.Details.ShouldNotBeNull().OwnType.ShouldBeNull();

        editor.SetType("number").ShouldBeTrue();
        editor.Details.ShouldNotBeNull().OwnType.ShouldBe("number");
        editor.SetDescription("Hard").ShouldBeTrue();
        editor.SetDeprecated(true, "Soon").ShouldBeTrue();
        editor.SetAlias("Enemy.Hp").ShouldBeTrue();
        editor.DetachAlias().ShouldBeTrue();
        editor.SetDescription("Enemy.Speed", "Harder").ShouldBeTrue();

        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        var text = editor.Layers[1].Text();
        text.ShouldContain("\"$type\": \"number\"", Case.Sensitive);
        text.ShouldContain("\"$description\": \"Harder\"", Case.Sensitive);
        text.ShouldContain("\"$deprecated\": \"Soon\"", Case.Sensitive);
    }

    // Both layers write the group, but only the base writes its description and type.
    [Fact]
    public async Task A_group_s_property_is_edited_in_the_layer_that_writes_the_one_shown()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy");
        editor.Details.ShouldNotBeNull().Description.ShouldBe("Every enemy");
        editor.Details.ShouldNotBeNull().OwnType.ShouldBe("number");

        editor.SetDescription(null).ShouldBeTrue();

        editor.Details.ShouldNotBeNull().Description.ShouldBeNull();
        editor.Layers[0].Text().ShouldNotContain("Every enemy", Case.Sensitive);
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
    }

    [Fact]
    public async Task Adding_writes_into_the_active_layer_creating_the_groups_it_lacks()
    {
        var editor = await Stacks.OpenAsync(new FakeFileAccess().Returns(Stacks.BaseName, Stacks.Base).Returns("empty.tokens.json", "{}\n"));
        editor.Select("Enemy");

        editor.AddToken("Armor", null, "3", null).ShouldBeTrue();

        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers[1].Text().ShouldContain("Armor", Case.Sensitive);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Armor");

        editor.ActiveLayer = editor.Layers[0];
        editor.Select("Enemy");
        editor.AddGroup("Elite").ShouldBeTrue();
        editor.Layers[0].Text().ShouldContain("Elite", Case.Sensitive);
        editor.Layers[1].Text().ShouldNotContain("Elite", Case.Sensitive);
    }

    [Fact]
    public async Task Adding_a_token_a_lower_layer_has_overrides_it()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy");

        editor.AddToken("Hp", null, "99", null).ShouldBeTrue();

        editor.GetShownValue("Enemy.Hp").ShouldBe("99");
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Details.ShouldNotBeNull().Overridden.ShouldHaveSingleItem().ValueJson.ShouldBe("10");
    }

    // Written below hard's Enemy.Rage, the add would change the file but nothing shown.
    [Fact]
    public async Task Adding_a_token_a_higher_layer_defines_is_refused_naming_that_layer()
    {
        var editor = await Stacks.OpenAsync();
        editor.ActiveLayer = editor.Layers[0];
        editor.Select("Enemy");

        editor.AddToken("Rage", null, "5", null).ShouldBeFalse();

        editor.EditMessage.ShouldBe("Enemy.Rage is already defined in hard.tokens.json, which overrides this layer; select that layer to edit it.");
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
        editor.IsDirty.ShouldBeFalse();
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Adding_a_group_a_higher_layer_defines_is_refused_naming_that_layer()
    {
        var editor = await Stacks.OpenAsync();
        editor.ActiveLayer = editor.Layers[0];
        editor.Select("Enemy");

        editor.AddGroup("Rage").ShouldBeFalse();

        editor.EditMessage.ShouldBe("Enemy.Rage is already defined in hard.tokens.json, which overrides this layer; select that layer to edit it.");
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.IsDirty.ShouldBeFalse();
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Deleting_an_override_shows_the_value_below_and_keeps_the_token_selected()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Speed");

        editor.DeleteSelected().ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        editor.GetShownValue("Enemy.Speed").ShouldBe("120");
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers.Select(l => l.IsDirty).ShouldBe([false, true]);
    }

    [Fact]
    public async Task A_duplicate_is_written_beside_the_token_in_its_own_layer()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Hp");

        editor.DuplicateSelected().ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Hp copy");
        editor.Layers[0].Text().ShouldContain("Hp copy", Case.Sensitive);
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
    }

    // Both layers write Enemy; a copy of either part alone would miss the other.
    [Fact]
    public async Task Duplicating_a_group_several_layers_write_is_refused_naming_the_files()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy");

        editor.DuplicateSelected().ShouldBeFalse();

        editor.EditMessage.ShouldBe(
            "Enemy is written in base.tokens.json and hard.tokens.json; a copy would miss the parts in the other files. "
            + "Duplicate its tokens one by one, or make the group in one file.");
        editor.EditError.ShouldBeNull();
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
        editor.IsDirty.ShouldBeFalse();
        editor.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public async Task Duplicating_a_group_one_layer_writes_copies_it_in_that_layer()
    {
        var editor = await Stacks.OpenAsync(new FakeFileAccess()
            .Returns(Stacks.BaseName, Stacks.Base)
            .Returns(Stacks.HardName, "{ \"Boss\": { \"$type\": \"number\", \"Hp\": { \"$value\": 50 } } }\n"));
        editor.Select("Boss");

        editor.DuplicateSelected().ShouldBeTrue(editor.EditMessage);

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Boss copy");
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers[1].Text().ShouldContain("Boss copy", Case.Sensitive);
    }

    [Fact]
    public async Task A_rename_touching_two_layers_marks_both_dirty_and_one_undo_restores_both()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Hp");

        editor.RenameSelected("Health").ShouldBeTrue();

        editor.Layers.Select(l => l.IsDirty).ShouldBe([true, true]);
        var after = editor.Layers.Select(l => l.Text()).ToArray();
        after[0].ShouldContain("\"Health\"", Case.Sensitive);
        after[1].ShouldContain("{Enemy.Health}", Case.Sensitive);

        editor.Undo().ShouldBeTrue();
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
        editor.Layers.Select(l => l.IsDirty).ShouldBe([false, false]);
        editor.IsDirty.ShouldBeFalse();
        editor.CanUndo.ShouldBeFalse();
        editor.Errors.ShouldBeEmpty();

        editor.Redo().ShouldBeTrue();
        editor.Layers.Select(l => l.Text()).ShouldBe(after);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Health");
    }

    [Fact]
    public async Task Edits_to_different_layers_undo_and_redo_in_order_also_after_a_reorder()
    {
        var editor = await Stacks.OpenAsync();
        var (bottom, top) = (editor.Layers[0], editor.Layers[1]);
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();
        editor.Select("Enemy.Speed");
        editor.EditValue("160").ShouldBeTrue();
        editor.Select("Enemy.Hp");
        editor.RenameSelected("Health").ShouldBeTrue();
        var after = (bottom.Text(), top.Text());

        editor.MoveLayer(top, 0);

        editor.CanUndo.ShouldBeTrue();
        editor.Undo().ShouldBeTrue();
        editor.Undo().ShouldBeTrue();
        top.Text().ShouldBe(Stacks.Hard);
        editor.Undo().ShouldBeTrue();
        bottom.Text().ShouldBe(Stacks.Base);
        editor.IsDirty.ShouldBeFalse();
        editor.Redo().ShouldBeTrue();
        editor.Redo().ShouldBeTrue();
        editor.Redo().ShouldBeTrue();

        (bottom.Text(), top.Text()).ShouldBe(after);
    }

    // A step recorded against other files could leave the added file's aliases naming nothing, and a step that changed a
    // removed layer can no longer be applied whole.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Adding_or_removing_a_layer_clears_the_history(bool add)
    {
        var editor = await Stacks.OpenAsync(Stacks.Files().Returns("other.tokens.json", "{}"));
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();
        editor.RenameSelected("Health").ShouldBeTrue();
        editor.Undo().ShouldBeTrue();
        editor.CanUndo.ShouldBeTrue();
        editor.CanRedo.ShouldBeTrue();

        (add
            ? await editor.AddLayerAsync(TestContext.Current.CancellationToken)
            : await editor.RemoveLayerAsync(editor.Layers[1], TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.CanUndo.ShouldBeFalse();
        editor.CanRedo.ShouldBeFalse();
        editor.Layers[0].IsDirty.ShouldBeTrue();
    }

    [Fact]
    public async Task A_change_made_outside_the_editor_to_any_layer_clears_the_history()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Speed");
        editor.EditValue("160").ShouldBeTrue();

        // A description changes no resolved value, so the set raises no event for it.
        editor.Layers[0].Document.SetDescription("Enemy.Hp", "Changed elsewhere").Error.ShouldBeNull();

        editor.Undo().ShouldBeFalse();
        editor.CanUndo.ShouldBeFalse();
        editor.Layers[0].Text().ShouldContain("Changed elsewhere", Case.Sensitive);
        editor.Layers[1].Text().ShouldContain("160", Case.Sensitive);
    }

    // The override layer's alias names the base's token.
    [Fact]
    public async Task A_refused_edit_changes_no_layer()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Hp");

        editor.DeleteSelected().ShouldBeFalse();

        editor.EditMessage.ShouldNotBeNull().ShouldContain("Enemy.Rage", Case.Sensitive);
        editor.Layers[0].Text().ShouldBe(Stacks.Base);
        editor.Layers[1].Text().ShouldBe(Stacks.Hard);
        editor.CanUndo.ShouldBeFalse();
    }
}

using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// The type-and-value edit, Detach for untyped aliases and <c>$ref</c> tokens, a copied <c>$root</c>, edits addressed to
/// a path that keep the selection and give the undo step that path, the history's bound and memory, and a selection
/// change on a 5,000-token file.
/// </summary>
public sealed class FixRoundTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 16 },
            "Run": { "$value": "{Enemy.Speed}" }
          },
          "size": { "$type": "number", "$value": 8 },
          "gap": { "$type": "number", "$value": 8 },
          "loose": { "$value": "{size}" },
          "pointer": { "$ref": "#/size" },
          "typedPointer": { "$type": "number", "$ref": "#/size" },
          "accent": {
            "$root": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } }
          }
        }
        """;

    private static byte[] Bytes(EditorViewModel editor) => editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    private static byte[] Expected(System.Func<TokenDocument, TokenSet, TokenEditResult> edit)
    {
        var document = TokenDocument.Load(Game);
        var set = new TokenSet();
        set.AddLayer(document);
        edit(document, set).Error.ShouldBeNull();
        return document.ToUtf8Bytes();
    }

    [Fact]
    public async Task SetTypeAndValue_changes_the_selected_token_s_type_and_value_in_one_undo_step()
    {
        var editor = await Editors.OpenAsync(Game);
        var before = Bytes(editor);
        editor.Select("gap").ShouldBeTrue();

        editor.SetTypeAndValue("dimension", """{ "value": 8, "unit": "px" }""").ShouldBeTrue();

        Bytes(editor).ShouldBe(Expected((document, _) => document.SetTypeAndValue("gap", "dimension", """{ "value": 8, "unit": "px" }""")));
        editor.Details.ShouldNotBeNull().Type.ShouldBe("dimension");
        editor.UndoDescription.ShouldBe("Undo change type of gap");
        editor.Undo().ShouldBeTrue();
        Bytes(editor).ShouldBe(before);
    }

    [Fact]
    public async Task Detaching_an_alias_with_no_type_of_its_own_writes_the_target_s_type_with_the_value()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("loose").ShouldBeTrue();

        editor.DetachAlias().ShouldBeTrue();

        Bytes(editor).ShouldBe(Expected((document, _) => document.SetTypeAndValue("loose", "number", "8")));
    }

    [Fact]
    public async Task Detaching_an_alias_that_takes_its_type_from_its_group_writes_only_the_value()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Run").ShouldBeTrue();

        editor.DetachAlias().ShouldBeTrue();

        Bytes(editor).ShouldBe(Expected((document, _) => document.SetRawValue("Enemy.Run", "16")));
    }

    [Theory]
    [InlineData("pointer", "number")]
    [InlineData("typedPointer", "number")]
    public async Task Detaching_a_ref_token_replaces_the_pointer_with_the_value(string path, string type)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select(path).ShouldBeTrue();

        editor.DetachAlias().ShouldBeTrue();

        Bytes(editor).ShouldBe(Expected((document, _) => document.SetTypeAndValue(path, type, "8")));
        editor.Details.ShouldNotBeNull().Uses.ShouldBeEmpty();
    }

    [Fact]
    public async Task Duplicating_a_root_token_names_the_copy_root_copy()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("accent.$root").ShouldBeTrue();

        editor.DuplicateSelected().ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("accent.root copy");
        editor.Select("accent.$root").ShouldBeTrue();
        editor.DuplicateSelected().ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("accent.root copy 2");
    }

    [Fact]
    public async Task A_description_set_by_path_keeps_the_selection_and_the_expansion_and_undo_shows_the_token()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("size").ShouldBeTrue();
        editor.Roots[0].IsExpanded.ShouldBeFalse();

        editor.SetDescription("Enemy.Speed", "Walk speed").ShouldBeTrue();

        Bytes(editor).ShouldBe(Expected((document, _) => document.SetDescription("Enemy.Speed", "Walk speed")));
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("size");
        editor.Roots[0].IsExpanded.ShouldBeFalse();
        editor.Undo().ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task Deprecation_and_rename_by_path_keep_the_selection()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("size").ShouldBeTrue();

        editor.SetDeprecated("Enemy.Speed", true, "Use size").ShouldBeTrue();
        editor.Rename("Enemy.Speed", "Pace").ShouldBeTrue();

        Bytes(editor).ShouldBe(Expected((document, set) =>
        {
            document.SetDeprecated("Enemy.Speed", true, "Use size").Error.ShouldBeNull();
            return set.Rename("Enemy.Speed", "Pace");
        }));
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("size");
    }

    [Fact]
    public async Task Renaming_the_group_that_holds_the_selection_by_path_keeps_the_selection_under_its_new_path()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Run").ShouldBeTrue();

        editor.Rename("Enemy", "Foe").ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Foe.Run");
    }

    [Fact]
    public async Task A_typed_value_set_by_path_records_that_token_as_the_undo_step_s_selection()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("size").ShouldBeTrue();

        editor.EditTypedValue("Enemy.Speed", 20.0).ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("size");
        editor.Undo().ShouldBeTrue();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        editor.Select("size").ShouldBeTrue();
        editor.Redo().ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task The_history_keeps_the_last_thousand_steps()
    {
        var editor = await Editors.OpenAsync("""{ "n": { "$type": "number", "$value": 0 } }""");
        editor.Select("n").ShouldBeTrue();
        for (var i = 1; i <= 1001; i++)
        {
            editor.EditTypedValue((double)i).ShouldBeTrue();
        }

        var undone = 0;
        while (editor.Undo())
        {
            undone++;
        }

        undone.ShouldBe(1000);
        editor.Details.ShouldNotBeNull().Value.ShouldBe("1");
    }

    [Fact]
    public async Task Steps_that_leave_the_expansion_alone_share_one_record_of_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed").ShouldBeTrue();

        editor.EditTypedValue(20.0).ShouldBeTrue();
        editor.EditTypedValue(21.0).ShouldBeTrue();

        editor.DistinctExpansionRecords.ShouldBe(1);
    }

    [Fact]
    public async Task Each_step_has_its_own_identity_even_with_the_same_description()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("gap").ShouldBeTrue();
        editor.UndoStep.ShouldBeNull();

        editor.EditTypedValue(9.0).ShouldBeTrue();
        var first = editor.UndoStep.ShouldNotBeNull();
        editor.EditTypedValue(10.0).ShouldBeTrue();
        var second = editor.UndoStep.ShouldNotBeNull();

        editor.UndoDescription.ShouldBe("Undo edit gap");
        second.ShouldNotBeSameAs(first);
        editor.Undo().ShouldBeTrue();
        editor.UndoStep.ShouldBeSameAs(first);
        editor.Redo().ShouldBeTrue();
        editor.UndoStep.ShouldBeSameAs(second);
    }

    [Fact]
    public async Task Changing_the_selection_on_a_five_thousand_token_file_stays_fast()
    {
        var editor = await Editors.OpenAsync(BigFile(50, 100));
        editor.Select("g0.t0").ShouldBeTrue();
        _ = editor.Details.ShouldNotBeNull().OwnType;
        _ = editor.Details.UsedBy;

        var watch = Stopwatch.StartNew();
        const int selections = 200;
        for (var i = 0; i < selections; i++)
        {
            editor.Select($"g{i % 50}.t{(i * 7) % 100}").ShouldBeTrue();
            _ = editor.Details.ShouldNotBeNull().OwnType;
            _ = editor.Details.UsedBy;
            _ = editor.GetAliasCandidates("t1");
        }

        var perSelection = watch.Elapsed.TotalMilliseconds / selections;
        TestContext.Current.SendDiagnosticMessage($"Selection change on 5,000 tokens: {perSelection:F2} ms");
        perSelection.ShouldBeLessThan(40);
    }

    internal static string BigFile(int groups, int perGroup)
    {
        var json = new StringBuilder("{");
        for (var g = 0; g < groups; g++)
        {
            json.Append(g == 0 ? string.Empty : ",").Append($"\"g{g}\": {{ \"$type\": \"number\"");
            for (var t = 0; t < perGroup; t++)
            {
                json.Append(t % 10 == 9 ? $", \"t{t}\": {{ \"$value\": \"{{g{g}.t0}}\" }}" : $", \"t{t}\": {{ \"$value\": {t} }}");
            }

            json.Append('}');
        }

        return json.Append('}').ToString();
    }
}

using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// The editor reads the open document through one live <see cref="TokenSet"/> and refreshes from its events, so a
/// change to the document from outside the editor (another view, a future reload) reaches the tree and the details.
/// </summary>
public sealed class LiveSetTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Hp": { "$value": "{Enemy.Speed}" }
          }
        }
        """;

    [Fact]
    public async Task An_edit_made_to_the_document_outside_the_editor_refreshes_the_details_and_the_errors()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Hp");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.Document.ShouldNotBeNull().SetValue("Enemy.Speed", 140).Applied.ShouldBeTrue();

        editor.Details.ShouldNotBeNull().Value.ShouldBe("140");
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Hp");
        changed.ShouldContain(nameof(EditorViewModel.Details));
    }

    [Fact]
    public async Task The_errors_name_the_open_document()
    {
        var editor = await Editors.OpenAsync("""{ "a": { "$type": "number", "$value": "{missing}" } }""");

        editor.Errors.ShouldHaveSingleItem().Document.ShouldBeSameAs(editor.Document);
    }

    [Fact]
    public async Task An_edit_through_the_editor_refreshes_once()
    {
        var editor = await Editors.OpenAsync("""{ "Enemy": { "$type": "number", "Speed": { "$value": "fast" } } }""");
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        // Fixing the token changes its value and the errors, so the set raises Changed and ErrorsChanged.
        editor.EditValue("3").ShouldBeTrue();

        changed.FindAll(name => name == nameof(EditorViewModel.Roots)).Count.ShouldBe(1);
        editor.Errors.ShouldBeEmpty();
    }
}

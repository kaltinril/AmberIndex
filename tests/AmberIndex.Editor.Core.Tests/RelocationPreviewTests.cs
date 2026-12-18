using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// T19.6.3: before a rename or move, the editor lists the references the library will rewrite (aliases, aliases inside
/// composite values, <c>$ref</c> pointers and <c>$extends</c>, in any layer), worked out by a dry run of the library's own
/// edit on copies; each list is checked against what the real edit then writes.
/// </summary>
public sealed class RelocationPreviewTests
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

    private const string Composite = """
        {
          "brand": { "$type": "color", "amber": { "$value": { "colorSpace": "srgb", "components": [0.9, 0.5, 0.1] } } },
          "size": { "$type": "dimension", "edge": { "$value": { "value": 1, "unit": "px" } } },
          "line": {
            "$type": "border",
            "$value": { "color": "{brand.amber}", "width": "{size.edge}", "style": "solid" }
          }
        }
        """;

    private const string Extends = """
        {
          "base": { "$type": "number", "small": { "$value": 1 } },
          "theme": { "$extends": "{base}", "large": { "$value": 9 } },
          "lib": { }
        }
        """;

    private const string BaseLayer = """
        {
          "Enemy": { "$type": "number", "Speed": { "$value": 120 }, "Run": { "$value": "{Enemy.Speed}" } }
        }
        """;

    private const string TopLayer = """
        {
          "Enemy": { "Dash": { "$value": "{Enemy.Speed}" } },
          "Boss": { "$type": "number", "Pace": { "$value": { "$ref": "#/Enemy/Speed/$value" } } }
        }
        """;

    private static async Task<EditorViewModel> StackAsync()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("base.tokens.json", BaseLayer, "base").Returns("top.tokens.json", TopLayer, "top"));
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        return editor;
    }

    private static (string Layer, string Path, string Member, string Old, string New)[] Rows(RelocationPreview preview) =>
        preview.Rewrites.Select(r => (r.Layer.FileName, r.Path, r.Member, r.OldText, r.NewText)).ToArray();

    // Applies the real edit and works out, from each layer's bytes before and after it, every own member ($value, $ref,
    // $extends, ...) of a token or group outside the moved item whose text it changed: what the preview must list, in any
    // order (the tests' own lists give the order).
    private static (string Layer, string Path, string Member, string Old, string New)[] RealRewrites(EditorViewModel editor, string oldPath, string newPath, Func<bool> edit)
    {
        var before = editor.Layers.Select(layer => layer.Document.ToUtf8Bytes()).ToArray();
        edit().ShouldBeTrue(editor.EditMessage);
        var found = new List<(string, string, string, string, string)>();
        for (var i = 0; i < editor.Layers.Count; i++)
        {
            var old = Members(before[i], oldPath);
            var now = Members(editor.Layers[i].Document.ToUtf8Bytes(), newPath);
            foreach (var (key, text) in old)
            {
                var after = now.GetValueOrDefault(key, string.Empty);
                if (after != text)
                {
                    found.Add((editor.Layers[i].FileName, key.Path, key.Member, text, after));
                }
            }
        }

        return found.ToArray();
    }

    private static Dictionary<(string Path, string Member), string> Members(byte[] text, string excluded)
    {
        var members = new Dictionary<(string Path, string Member), string>();
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var pending = new Stack<(string Path, JsonElement Element)>();
        pending.Push((string.Empty, document.RootElement));
        while (pending.Count > 0)
        {
            var (path, element) = pending.Pop();
            if (path == excluded || path.StartsWith(excluded + ".", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var member in element.EnumerateObject())
            {
                if (member.Name.StartsWith('$'))
                {
                    members[(path, member.Name)] = member.Value.GetRawText();
                }
                else if (member.Value.ValueKind == JsonValueKind.Object)
                {
                    pending.Push((path.Length == 0 ? member.Name : path + "." + member.Name, member.Value));
                }
            }
        }

        return members;
    }

    [Fact]
    public async Task A_rename_lists_the_aliases_and_pointers_it_rewrites_and_not_those_inside_the_renamed_group()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy");

        var preview = editor.PreviewRename("Enemy", "Foe");

        preview.Error.ShouldBeNull();
        Rows(preview).ShouldBe(
        [
            ("game.tokens.json", "Chase", "$value", "\"{Enemy.Speed}\"", "\"{Foe.Speed}\""),
            ("game.tokens.json", "Ref", "$value", "{ \"$ref\": \"#/Enemy/Elite/Boost/$value\" }", "{ \"$ref\": \"#/Foe/Elite/Boost/$value\" }"),
        ]);
        Rows(preview).ShouldBe(RealRewrites(editor, "Enemy", "Foe", () => editor.RenameSelected("Foe")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_rename_of_a_token_lists_the_aliases_naming_it_inside_its_own_group_too()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        var preview = editor.PreviewRename("Enemy.Speed", "Pace");

        Rows(preview).ShouldBe(
        [
            ("game.tokens.json", "Enemy.Hp", "$value", "\"{Enemy.Speed}\"", "\"{Enemy.Pace}\""),
            ("game.tokens.json", "Chase", "$value", "\"{Enemy.Speed}\"", "\"{Enemy.Pace}\""),
        ]);
        Rows(preview).ShouldBe(RealRewrites(editor, "Enemy.Speed", "Enemy.Pace", () => editor.RenameSelected("Pace")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_rename_lists_an_alias_inside_a_composite_value()
    {
        var editor = await Editors.OpenAsync(Composite);
        editor.Select("brand.amber");

        var preview = editor.PreviewRename("brand.amber", "gold");

        var row = preview.Rewrites.ShouldHaveSingleItem();
        (row.Path, row.Member).ShouldBe(("line", "$value"));
        row.OldExcerpt.ShouldBe("\"{brand.amber}\"");
        row.NewExcerpt.ShouldBe("\"{brand.gold}\"");
        Rows(preview).ShouldBe(RealRewrites(editor, "brand.amber", "brand.gold", () => editor.RenameSelected("gold")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_move_lists_the_extends_it_rewrites()
    {
        var editor = await Editors.OpenAsync(Extends);
        editor.Select("base");

        var preview = editor.PreviewMove("base", "lib");

        Rows(preview).ShouldBe([("game.tokens.json", "theme", "$extends", "\"{base}\"", "\"{lib.base}\"")]);
        Rows(preview).ShouldBe(RealRewrites(editor, "base", "lib.base", () => editor.MoveSelected("lib")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_move_of_a_token_lists_the_alias_and_the_pointer_naming_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Elite.Boost");

        var preview = editor.PreviewMove("Enemy.Elite.Boost", "Enemy");

        var row = preview.Rewrites.ShouldHaveSingleItem();
        row.Path.ShouldBe("Ref");
        row.OldExcerpt.ShouldBe("\"#/Enemy/Elite/Boost/$value\"");
        row.NewExcerpt.ShouldBe("\"#/Enemy/Boost/$value\"");
        Rows(preview).ShouldBe(RealRewrites(editor, "Enemy.Elite.Boost", "Enemy.Boost", () => editor.MoveSelected("Enemy")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_rename_touching_two_layers_lists_the_rewrites_of_each_with_its_layer()
    {
        var editor = await StackAsync();
        editor.Select("Enemy.Speed");

        var preview = editor.PreviewRename("Enemy.Speed", "Walk");

        Rows(preview).ShouldBe(
        [
            ("base.tokens.json", "Enemy.Run", "$value", "\"{Enemy.Speed}\"", "\"{Enemy.Walk}\""),
            ("top.tokens.json", "Enemy.Dash", "$value", "\"{Enemy.Speed}\"", "\"{Enemy.Walk}\""),
            ("top.tokens.json", "Boss.Pace", "$value", "{ \"$ref\": \"#/Enemy/Speed/$value\" }", "{ \"$ref\": \"#/Enemy/Walk/$value\" }"),
        ]);
        preview.Rewrites[0].Layer.ShouldBeSameAs(editor.Layers[0]);
        preview.Rewrites[1].Layer.ShouldBeSameAs(editor.Layers[1]);
        Rows(preview).ShouldBe(RealRewrites(editor, "Enemy.Speed", "Enemy.Walk", () => editor.RenameSelected("Walk")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_rename_lists_only_the_references_to_what_it_renames()
    {
        var editor = await Editors.OpenAsync(Game);

        var preview = editor.PreviewRename("Enemy.Elite.Boost", "Lift");

        preview.Error.ShouldBeNull();
        preview.Rewrites.ShouldHaveSingleItem().Path.ShouldBe("Ref");
        editor.PreviewRename("Chase", "Follow").Rewrites.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_dry_run_gives_the_library_s_refusal_and_lists_nothing()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        var preview = editor.PreviewRename("Enemy.Speed", "Hp");

        preview.Error.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.DuplicateKey);
        preview.Rewrites.ShouldBeEmpty();
        editor.RenameSelected("Hp").ShouldBeFalse();
        editor.EditError.ShouldNotBeNull().Message.ShouldBe(preview.Error.Message);
    }

    [Fact]
    public async Task A_preview_changes_no_document_selection_history_or_unsaved_state()
    {
        var editor = await StackAsync();
        editor.Select("Enemy.Run");
        editor.EditValue("5").ShouldBeTrue();
        var texts = editor.Layers.Select(layer => layer.Document.ToUtf8Bytes()).ToArray();
        var versions = editor.Layers.Select(layer => layer.Document.Version).ToArray();
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.PreviewRename("Enemy.Speed", "Walk").Rewrites.Count.ShouldBe(2);
        editor.PreviewMove("Enemy.Speed", "Boss").Rewrites.Count.ShouldBe(2);

        editor.Layers.Select(layer => layer.Document.ToUtf8Bytes()).ShouldBe(texts);
        editor.Layers.Select(layer => layer.Document.Version).ShouldBe(versions);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Run");
        editor.UndoDescription.ShouldBe("Undo edit Enemy.Run");
        editor.Layers.Select(layer => layer.IsDirty).ShouldBe([true, false]);
        changed.ShouldBeEmpty();
    }

    // A member written twice: each occurrence is compared with the same occurrence after the edit, so the 5 the rename
    // leaves alone is not listed against the alias after it.
    [Fact]
    public async Task A_member_written_twice_lists_only_the_occurrence_the_rename_rewrites()
    {
        const string Json = """{"a":{"$type":"number","x":{"$value":1}},"c":{"$type":"number","$value":5,"$value":"{a.x}"}}""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("a.x");

        var preview = editor.PreviewRename("a.x", "y");

        Rows(preview).ShouldBe([("game.tokens.json", "c", "$value", "\"{a.x}\"", "\"{a.y}\"")]);
        editor.RenameSelected("y").ShouldBeTrue(editor.EditMessage);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json.Replace("\"x\"", "\"y\"").Replace("{a.x}", "{a.y}"));
    }

    // Only the group written last counts, so the rename rewrites only its alias, and the earlier g.r is not listed
    // against it.
    [Fact]
    public async Task A_group_written_twice_lists_only_the_occurrence_the_rename_rewrites()
    {
        const string Json = """{"a":{"$type":"number","x":{"$value":1}},"g":{"$type":"number","r":{"$value":"{a.x}"}},"g":{"$type":"number","r":{"$value":"{a.x}"}}}""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("a.x");

        var preview = editor.PreviewRename("a.x", "y");

        Rows(preview).ShouldBe([("game.tokens.json", "g.r", "$value", "\"{a.x}\"", "\"{a.y}\"")]);
        editor.RenameSelected("y").ShouldBeTrue(editor.EditMessage);
        var last = Json.LastIndexOf("{a.x}", StringComparison.Ordinal);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json[..last].Replace("\"x\"", "\"y\"") + "{a.y}" + Json[(last + 5)..]);
    }
}

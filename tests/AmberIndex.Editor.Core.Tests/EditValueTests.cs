using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F04.1, F04.6: value edits through the view model call the library's value edits and refresh the tree; a refused edit
/// shows why and leaves the document, the tree and the selection unchanged.
/// </summary>
public sealed class EditValueTests
{
    private const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Hp": { "$value": "{Enemy.Speed}" },
            "Mood": { "$value": "fast" }
          },
          "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } },
          "shade": { "$type": "color", "$value": "{accent}" }
        }
        """;

    [Fact]
    public async Task A_number_token_is_edited_with_a_number_field_and_any_other_token_with_raw_JSON()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.ValueEditKind.ShouldBe(ValueEditKind.None);

        editor.Select("Enemy");
        editor.ValueEditKind.ShouldBe(ValueEditKind.None);

        editor.Select("Enemy.Speed");
        editor.ValueEditKind.ShouldBe(ValueEditKind.Number);

        editor.Select("accent");
        editor.ValueEditKind.ShouldBe(ValueEditKind.RawJson);
    }

    [Fact]
    public async Task A_number_edit_writes_the_same_bytes_as_the_library_and_shows_the_new_value()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.SetValue("Enemy.Speed", 140d).Applied.ShouldBeTrue();
        editor.Select("Enemy.Speed");

        editor.EditValue("140").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        editor.Details.ShouldNotBeNull().Value.ShouldBe("140");
        editor.EditError.ShouldBeNull();
        editor.EditMessage.ShouldBeNull();
    }

    [Fact]
    public async Task An_edit_refreshes_the_tokens_that_depend_on_the_edited_one()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue("0.35");

        editor.Select("Enemy.Hp");
        editor.Details.ShouldNotBeNull().Value.ShouldBe("0.35");
    }

    [Fact]
    public async Task A_raw_JSON_edit_writes_the_same_bytes_as_the_library()
    {
        const string Value = """{ "colorSpace": "srgb", "components": [0, 0, 1] }""";
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.SetRawValue("accent", Value).Applied.ShouldBeTrue();
        editor.Select("accent");

        editor.EditValue(Value).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        editor.Details.ShouldNotBeNull().Value.ShouldBe(Value);
    }

    [Fact]
    public async Task An_edit_that_fixes_a_token_updates_the_tree_and_the_errors()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Mood");
        editor.SelectedNode.ShouldNotBeNull().IsInError.ShouldBeTrue();
        editor.Errors.ShouldNotBeEmpty();

        editor.EditValue("3").ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().IsInError.ShouldBeFalse();
        editor.Roots[0].Children[2].ShouldBeSameAs(editor.SelectedNode);
        editor.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_edit_keeps_the_expanded_groups_expanded_and_the_collapsed_ones_collapsed()
    {
        const string Json = """
            {
              "Enemy": { "$type": "number", "Speed": { "$value": 120 } },
              "Other": { "$type": "number", "x": { "$value": 1 } },
              "Closed": { "$type": "number", "y": { "$value": 2 } }
            }
            """;
        var editor = await Editors.OpenAsync(Json);
        editor.Roots[1].IsExpanded = true;
        editor.Select("Enemy.Speed");

        editor.EditValue("1").ShouldBeTrue();

        editor.Roots[0].IsExpanded.ShouldBeTrue();
        editor.Roots[1].IsExpanded.ShouldBeTrue();
        editor.Roots[2].IsExpanded.ShouldBeFalse();
    }

    [Fact]
    public async Task Applying_the_shown_value_of_a_number_alias_keeps_the_alias()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Hp");
        var shown = editor.Details.ShouldNotBeNull().Value.ShouldNotBeNull();
        shown.ShouldBe("120");

        editor.EditValue(shown).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Game);
        editor.EditError.ShouldBeNull();
        editor.EditMessage.ShouldBeNull();
    }

    [Fact]
    public async Task Applying_the_shown_value_of_a_color_alias_keeps_the_alias()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("shade");
        var shown = editor.Details.ShouldNotBeNull().Value.ShouldNotBeNull();

        editor.EditValue(shown).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Game);
    }

    [Theory]
    [InlineData("120.0")]
    [InlineData("+120")]
    [InlineData("120 ")]
    [InlineData("1.2e2")]
    public async Task The_shown_number_of_an_alias_spelled_another_way_keeps_the_alias(string text)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Hp");

        editor.EditValue(text).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task Another_number_on_an_alias_writes_the_literal()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Hp");

        editor.EditValue("121").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(1);
        editor.Document.ToString().ShouldContain("\"Hp\": { \"$value\": 121 }", Case.Sensitive);
        editor.Details.ShouldNotBeNull().Value.ShouldBe("121");
    }

    [Theory]
    [InlineData("Enemy.Hp", "{Enemy.Speed}")]
    [InlineData("Enemy.Hp", " {Enemy.Speed} ")]
    [InlineData("shade", "{accent}")]
    public async Task Applying_the_alias_as_written_keeps_it(string path, string text)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select(path);

        editor.EditValue(text).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Game);
        editor.EditMessage.ShouldBeNull();
    }

    [Fact]
    public async Task A_typed_alias_points_a_number_token_at_another_token()
    {
        const string Json = """{ "a": { "$type": "number", "$value": 1 }, "b": { "$type": "number", "$value": 2 }, "c": { "$type": "number", "$value": "{a}" } }""";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("c");

        editor.EditValue("{b}").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Json.Replace("\"{a}\"", "\"{b}\"", StringComparison.Ordinal));
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{b}");
        editor.Details.Value.ShouldBe("2");
    }

    // A typed alias is written as typed, escaped only where JSON requires: a name with non-ASCII letters or a plus sign
    // keeps them, as the library's SetAlias writes it.
    [Theory]
    [InlineData("Größe")]
    [InlineData("a+b")]
    [InlineData("Ünïcödé.<tag>")]
    public async Task A_typed_alias_is_written_as_typed(string name)
    {
        var json = "{ \"" + name.Replace(".", "\": { \"", StringComparison.Ordinal) + "\": { \"$type\": \"number\", \"$value\": 1 }" + (name.Contains('.', StringComparison.Ordinal) ? " }" : "") + ", \"b\": { \"$type\": \"number\", \"$value\": 2 } }";
        var editor = await Editors.OpenAsync(json);
        editor.Select("b");

        editor.EditValue("{" + name + "}").ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToString().ShouldContain("\"$value\": \"{" + name + "}\"", Case.Sensitive);
        editor.Details.ShouldNotBeNull().Alias.ShouldBe("{" + name + "}");
    }

    // A string value holding an unpaired surrogate escape has no text: selecting it, and editing it, never throws.
    [Theory]
    [InlineData("number", "1")]
    [InlineData("color", "\"\\uD800\"")]
    [InlineData("x-vendor", "\"\\uD800\"")]
    public async Task A_value_with_an_unpaired_surrogate_escape_is_selected_and_edited_without_throwing(string type, string text)
    {
        var json = "{\"s\": {\"$type\": \"" + type + "\", \"$value\": \"\\uD800\"}, \"b\": {\"$type\": \"number\", \"$value\": 2}}";
        var editor = await Editors.OpenAsync(json);

        editor.Select("s").ShouldBeTrue();
        editor.Details.ShouldNotBeNull().Alias.ShouldBeNull();
        Should.NotThrow(() => editor.EditValue(text));
    }

    [Fact]
    public async Task A_color_token_and_its_tree_node_give_the_resolved_color_and_others_none()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("shade");
        var color = editor.Details.ShouldNotBeNull().Color.ShouldNotBeNull();
        color.TryToSrgbBytes(out var red, out var green, out var blue, out var alpha).ShouldBeTrue();
        (red, green, blue, alpha).ShouldBe(((byte)255, (byte)128, (byte)0, (byte)255));
        editor.SelectedNode.ShouldNotBeNull().Color.ShouldBe(color);

        editor.Select("Enemy.Speed");
        editor.Details.ShouldNotBeNull().Color.ShouldBeNull();
        editor.SelectedNode.ShouldNotBeNull().Color.ShouldBeNull();
    }

    [Fact]
    public async Task A_typed_alias_that_would_make_a_cycle_gets_the_library_s_refusal()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue("{Enemy.Hp}").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.CircularAlias);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task A_typed_alias_to_a_missing_token_gets_the_library_s_refusal()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue("{Enemy.Missing}").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
    }

    [Fact]
    public async Task A_CRLF_raw_value_resubmitted_with_LF_line_breaks_keeps_the_alias()
    {
        const string Json = "{\r\n  \"accent\": {\r\n    \"$type\": \"color\",\r\n    \"$value\": {\r\n      \"colorSpace\": \"srgb\",\r\n      \"components\": [1, 0.5, 0]\r\n    }\r\n  },\r\n  \"shade\": { \"$type\": \"color\", \"$value\": \"{accent}\" }\r\n}\r\n";
        var editor = await Editors.OpenAsync(Json);
        editor.Select("shade");
        var shown = editor.Details.ShouldNotBeNull().Value.ShouldNotBeNull();
        shown.ShouldContain("\r\n", Case.Sensitive);

        editor.EditValue(shown.Replace("\r\n", "\n", StringComparison.Ordinal)).ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Json);
    }

    [Theory]
    [InlineData("""{ "colorSpace": "srgb", /* note */ "components": [1, 0.5, 0] }""")]
    [InlineData("""{ "colorSpace": "srgb", "components": [1, 0.5, 0], }""")]
    public async Task The_shown_value_typed_with_a_comment_or_trailing_comma_gets_the_library_s_refusal(string text)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("shade");

        editor.EditValue(text).ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MalformedJson);
        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
    }

    [Fact]
    public async Task Another_raw_value_on_an_alias_writes_it()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("shade");

        editor.EditValue("""{ "colorSpace": "srgb", "components": [0, 0, 1] }""").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(1);
        editor.Document.ToString().ShouldNotContain("\"{accent}\"", Case.Sensitive);
    }

    [Fact]
    public async Task Applying_the_shown_value_clears_a_previous_refusal()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("fast");

        editor.EditValue("120").ShouldBeTrue();

        editor.EditMessage.ShouldBeNull();
        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
    }

    [Fact]
    public async Task An_inherited_token_offers_no_value_edit_and_says_where_to_edit_it()
    {
        const string Json = """{ "base": { "$type": "number", "a": { "$value": 1 } }, "derived": { "$extends": "{base}" } }""";
        var editor = await Editors.OpenAsync(Json);

        editor.Select("derived.a");

        editor.ValueEditKind.ShouldBe(ValueEditKind.None);
        editor.Details.ShouldNotBeNull().InheritedNote.ShouldNotBeNull().ShouldContain("$extends", Case.Sensitive);
        Should.Throw<InvalidOperationException>(() => editor.EditValue("2"));
        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
    }

    [Fact]
    public async Task A_written_token_has_no_inherited_note()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("Enemy.Speed");

        editor.Details.ShouldNotBeNull().InheritedNote.ShouldBeNull();
    }

    [Fact]
    public async Task An_integer_beyond_double_precision_is_written_exactly()
    {
        var editor = await Editors.OpenAsync(Game);
        var expected = TokenDocument.Load(Game);
        expected.SetValue("Enemy.Speed", 9007199254740993L).Applied.ShouldBeTrue();
        editor.Select("Enemy.Speed");

        editor.EditValue("9007199254740993").ShouldBeTrue();

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
    }

    [Fact]
    public async Task A_number_too_small_for_a_double_is_written_as_zero()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        editor.EditValue("1e-400").ShouldBeTrue();

        editor.Details.ShouldNotBeNull().Value.ShouldBe("0");
    }

    [Fact]
    public async Task An_applied_edit_raises_PropertyChanged_for_the_tree_errors_selection_and_details()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.EditValue("1");

        changed.ShouldBe(
            [
                nameof(EditorViewModel.Errors), nameof(EditorViewModel.Roots), nameof(EditorViewModel.VisibleNodes),
                nameof(EditorViewModel.SelectedNode), nameof(EditorViewModel.Details), nameof(EditorViewModel.IsDirty),
                nameof(EditorViewModel.CanUndo), nameof(EditorViewModel.UndoDescription),
            ],
            ignoreOrder: true);
    }

    [Theory]
    [InlineData("fast")]
    [InlineData("")]
    [InlineData("0x10")]
    [InlineData("1,5")]
    public async Task The_number_field_rejects_text_that_is_not_a_number_without_calling_the_library(string text)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var details = editor.Details;

        editor.EditValue(text).ShouldBeFalse();

        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Game);
        editor.EditError.ShouldBeNull();
        editor.EditMessage.ShouldNotBeNull().ShouldContain("number", Case.Sensitive);
        editor.Details.ShouldBeSameAs(details);
    }

    [Fact]
    public async Task A_number_the_library_refuses_shows_its_error_and_leaves_everything_unchanged()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var roots = editor.Roots;
        var details = editor.Details;

        editor.EditValue("1e400").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.NumberOutOfRange);
        editor.EditMessage.ShouldBe(editor.EditError.Message);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
        editor.Roots.ShouldBeSameAs(roots);
        editor.Details.ShouldBeSameAs(details);
    }

    [Fact]
    public async Task Raw_JSON_the_library_refuses_shows_its_error_and_leaves_the_document_unchanged()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("accent");

        editor.EditValue("{ \"colorSpace\": ").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MalformedJson);
        editor.Document.ShouldNotBeNull().Version.ShouldBe(0);
        editor.Document.ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task An_edit_that_would_leave_a_dangling_alias_is_refused_with_the_library_error()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("shade");

        editor.EditValue("\"{nowhere}\"").ShouldBeFalse();

        editor.EditError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        editor.Document.ShouldNotBeNull().ToString().ShouldBe(Game);
    }

    [Fact]
    public async Task A_refused_edit_raises_PropertyChanged_only_for_the_edit_error()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.EditValue("1e400");

        changed.ShouldBe([nameof(EditorViewModel.EditError), nameof(EditorViewModel.EditMessage)], ignoreOrder: true);
    }

    [Fact]
    public async Task An_applied_edit_or_a_new_selection_clears_the_previous_refusal()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");
        editor.EditValue("fast");

        editor.EditValue("2").ShouldBeTrue();
        editor.EditMessage.ShouldBeNull();

        editor.EditValue("1e400");
        editor.Select("accent");
        editor.EditError.ShouldBeNull();
        editor.EditMessage.ShouldBeNull();
    }

    [Fact]
    public async Task Editing_with_no_token_selected_throws()
    {
        var editor = await Editors.OpenAsync(Game);
        Should.Throw<InvalidOperationException>(() => editor.EditValue("1"));

        editor.Select("Enemy");
        Should.Throw<InvalidOperationException>(() => editor.EditValue("1"));
    }

    [Fact]
    public async Task A_null_value_text_throws()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("Enemy.Speed");

        Should.Throw<ArgumentNullException>(() => editor.EditValue(null!)).ParamName.ShouldBe("text");
    }
}

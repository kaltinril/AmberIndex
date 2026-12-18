using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The inspector card: the typed value editor writes the token it was made for, the alias chip and picker, an explicit
/// Detach, the type dropdown, the description and deprecation fields, and the references.
/// </summary>
public sealed class InspectorTests
{
    private static async Task<(MainViewModel ViewModel, MainWindow Window)> OpenAsync(string json = Fixtures.Game)
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", json));
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        return (viewModel, window);
    }

    private static byte[] Expected(System.Func<TokenDocument, TokenSet, TokenEditResult> edit, string json = Fixtures.Game)
    {
        var document = TokenDocument.Load(Encoding.UTF8.GetBytes(json));
        var set = new TokenSet();
        set.AddLayer(document);
        edit(document, set).Error.ShouldBeNull();
        return document.ToUtf8Bytes();
    }

    private static byte[] Bytes(MainViewModel viewModel) => viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    [Fact]
    public Task A_color_token_shows_its_typed_editor_and_a_commit_writes_and_saves_the_bytes_of_SetValue() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("color.accent");
        Ui.Settle();

        var editor = window.Find<ContentControl>("ValueEditorHost").Content.ShouldBeOfType<ColorEditor>();
        object? committed = null;
        editor.ValueCommitted += (_, e) => committed = e.Value;
        window.Type(editor.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "HexBox"), "#00ff00");
        window.PressKey(Key.Enter);

        var color = committed.ShouldBeOfType<TokenColor>();
        var expected = Expected((document, _) => document.SetValue("color.accent", color));
        Bytes(viewModel).ShouldBe(expected);
        window.Find<Control>("DirtyMarker").IsEffectivelyVisible.ShouldBeTrue();

        window.Click(window.Find<Button>("SaveButton"));
        files.Saves.ShouldHaveSingleItem().Content.ShouldBe(expected);
    });

    [Fact]
    public Task A_typed_commit_that_lands_after_another_row_was_clicked_still_edits_the_token_it_was_typed_for() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var box = window.Find<ContentControl>("ValueEditorHost").GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "NumberBox");

        window.Type(box, "140");
        window.Click(MainViewTests.TreeLabel(window.Find<ListBox>("TokenTree"), "Spread"));

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetValue("Enemy.Speed", 140.0)));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Spread");
    });

    [Fact]
    public Task An_alias_shows_a_chip_with_its_target_and_the_resolved_value() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();

        viewModel.Editor.Select("Enemy.Run");
        Ui.Settle();

        window.Find<TextBlock>("AliasChipText").Text.ShouldBe("{Enemy.Speed}");
        window.Find<TextBlock>("ResolvedValueText").Text.ShouldBe("120");
        window.Find<ContentControl>("ValueEditorHost").Content.ShouldBeNull();
    });

    [Fact]
    public Task The_alias_picker_retargets_an_alias_to_the_candidate_picked() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Run");
        Ui.Settle();

        window.Click(window.Find<Button>("ChangeAliasButton"));
        var picker = window.Find<AliasPicker>("InspectorAliasPicker");
        picker.IsEffectivelyVisible.ShouldBeTrue();
        window.Type(picker.SearchBox, "Spread");
        picker.Candidates.Select(c => c.Path).ShouldContain("Enemy.Spread");
        picker.Candidates[0].Path.ShouldBe("Enemy.Spread");
        window.PressKey(Key.Enter);

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetAlias("Enemy.Run", "Enemy.Spread")));
        picker.IsEffectivelyVisible.ShouldBeFalse();
    });

    [Fact]
    public Task Make_alias_turns_a_literal_value_into_an_alias() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();

        window.Click(window.Find<Button>("MakeAliasButton"));
        var picker = window.Find<AliasPicker>("InspectorAliasPicker");
        window.Type(picker.SearchBox, "Enemy.Speed");
        window.PressKey(Key.Enter);

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetAlias("Enemy.Spread", "Enemy.Speed")));
    });

    [Fact]
    public Task Detach_replaces_the_alias_with_its_resolved_value_only_when_clicked() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Run");
        Ui.Settle();

        window.Click(window.Find<Button>("GoToTargetButton"));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        viewModel.Editor.Select("Enemy.Run");
        Ui.Settle();
        Bytes(viewModel).ShouldBe(before);

        window.Click(window.Find<Button>("DetachButton"));

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetRawValue("Enemy.Run", "120")));
        window.Find<ContentControl>("ValueEditorHost").Content.ShouldBeOfType<NumberEditor>();
    });

    [Fact]
    public Task The_type_dropdown_sets_the_token_s_own_type() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var types = window.Find<ComboBox>("TypeBox");
        types.SelectedItem.ShouldBeOfType<TypeChoice>().Value.ShouldBeNull();

        types.SelectedItem = types.Items.OfType<TypeChoice>().Single(c => c.Value == "number");
        Ui.Settle();

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetType("Enemy.Speed", "number")));
        window.Find<ComboBox>("TypeBox").SelectedItem.ShouldBeOfType<TypeChoice>().Value.ShouldBe("number");
    });

    [Fact]
    public Task The_type_dropdown_shows_the_inherit_choice_after_a_token_of_another_inherited_type_was_selected() => Headless.Run(async () =>
    {
        // The inherit choice is named for the type inherited, so the two tokens' lists differ in their first item.
        var (viewModel, window) = await OpenAsync(Fixtures.Showcase);
        viewModel.Editor.Select("brand.amber");
        Ui.Settle();
        window.Find<ComboBox>("TypeBox").SelectedItem.ShouldBeOfType<TypeChoice>().Label.ShouldBe("Inherit (color)");

        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        viewModel.SelectedTypeChoice.ShouldNotBeNull().Label.ShouldBe("Inherit (number)");
        window.Find<ComboBox>("TypeBox").SelectedItem.ShouldBeOfType<TypeChoice>().Label.ShouldBe("Inherit (number)");
    });

    [Fact]
    public Task A_type_change_that_would_break_a_token_naming_this_one_is_refused_with_a_warning_and_the_dropdown_goes_back() => Headless.Run(async () =>
    {
        // "twice" has a number $type of its own and aliases "base", so base cannot become a dimension.
        var (viewModel, window) = await OpenAsync(Types);
        var before = Bytes(viewModel);
        viewModel.Editor.Select("base");
        Ui.Settle();
        var types = window.Find<ComboBox>("TypeBox");

        types.SelectedItem = types.Items.OfType<TypeChoice>().Single(c => c.Value == "dimension");
        Ui.Settle();

        Bytes(viewModel).ShouldBe(before);
        viewModel.Toasts.Items.ShouldContain(t => t.IsWarning);
        types.SelectedItem.ShouldBeOfType<TypeChoice>().Value.ShouldBe("number");
    });

    [Fact]
    public Task The_description_is_written_when_the_box_loses_the_keyboard() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("DescriptionBox"), "Run speed");
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetDescription("Enemy.Speed", "Run speed")));
    });

    [Fact]
    public Task Escape_in_the_description_puts_back_what_the_file_says() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var box = window.Find<TextBox>("DescriptionBox");

        window.Type(box, "Something else");
        window.PressKey(Key.Escape);
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();

        box.Text.ShouldBe("Walk speed in pixels per second");
        Bytes(viewModel).ShouldBe(before);
    });

    [Fact]
    public Task The_deprecated_toggle_and_its_reason_write_deprecated() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Click(window.Find<ToggleSwitch>("DeprecatedToggle"));
        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetDeprecated("Enemy.Speed", true, null)));

        window.Type(window.Find<TextBox>("DeprecationReasonBox"), "Use Enemy.Pace");
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetDeprecated("Enemy.Speed", true, "Use Enemy.Pace")));
    });

    [Fact]
    public Task Renaming_in_the_inspector_s_name_box_writes_the_bytes_of_Rename() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.PressKey(Key.Enter);

        // Enemy.Run names it, so the rename lists that alias first; Enter applies it.
        viewModel.IsPromptOpen.ShouldBeTrue();
        window.PressKey(Key.Enter);

        Bytes(viewModel).ShouldBe(Expected((_, set) => set.Rename("Enemy.Speed", "Pace")));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");
    });

    [Fact]
    public Task The_references_list_the_alias_chain_and_the_tokens_that_use_this_one_and_each_goes_there() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        var usedBy = window.Find<ItemsControl>("UsedByList").GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UsedByItem");
        window.Click(usedBy);
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Run");

        var step = window.Find<ItemsControl>("UsesList").GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UsesStep");
        window.Click(step);
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    });

    [Fact]
    public Task A_raw_json_value_is_always_reachable_in_Advanced() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(Fixtures.Showcase);
        viewModel.Editor.Select("flags.debug");
        Ui.Settle();

        window.Find<ContentControl>("ValueEditorHost").Content.ShouldBeNull();
        window.Find<TextBlock>("ValueSummaryText").Text.ShouldBe("false");
        window.Find<Expander>("AdvancedExpander").IsExpanded = true;
        Ui.Settle();
        window.Type(window.Find<TextBox>("ValueBox"), "true");
        window.Click(window.Find<Button>("ApplyButton"));

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetRawValue("flags.debug", "true"), Fixtures.Showcase));
    });

    [Fact]
    public Task A_group_shows_its_token_count_and_adds_into_itself() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy");
        Ui.Settle();

        window.Find<TextBlock>("GroupTokenCount").Text.ShouldBe("3 tokens");
        window.Click(window.Find<Button>("AddTokenHereButton"));

        viewModel.IsAddOpen.ShouldBeTrue();
        viewModel.AddTarget.ShouldBe("Into Enemy");
    });


    private const string Types = """
        {
          "size": { "$type": "number", "$value": 16 },
          "gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
          "flag": { "$type": "boolean", "$value": true },
          "base": { "$type": "number", "$value": 2 },
          "twice": { "$type": "number", "$value": "{base}" }
        }
        """;

    private static void ChooseType(MainWindow window, string type)
    {
        var types = window.Find<ComboBox>("TypeBox");
        types.SelectedItem = types.Items.OfType<TypeChoice>().Single(c => c.Value == type);
        Ui.Settle();
    }

    [Fact]
    public Task Choosing_dimension_for_a_number_converts_16_to_16px_in_one_step_with_an_Undo_toast() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(Types);
        var before = Bytes(viewModel);
        viewModel.Editor.Select("size");
        Ui.Settle();

        ChooseType(window, "dimension");

        var json = TypedValues.ToJson(new TokenDimension(16, TokenDimensionUnit.Px));
        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetTypeAndValue("size", "dimension", json), Types));
        var toast = viewModel.Toasts.Items.Single(t => t.HasAction);
        toast.Message.ShouldContain("16px", Case.Sensitive);
        toast.RunAction();
        Ui.Settle();
        Bytes(viewModel).ShouldBe(before);
    });

    [Fact]
    public Task Choosing_number_for_a_dimension_keeps_its_number() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(Types);
        viewModel.Editor.Select("gap");
        Ui.Settle();

        ChooseType(window, "number");

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetTypeAndValue("gap", "number", "4"), Types));
    });

    [Fact]
    public Task A_value_that_cannot_be_converted_is_replaced_by_the_default_only_after_the_prompt_says_yes() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(Types);
        var before = Bytes(viewModel);
        viewModel.Editor.Select("flag");
        Ui.Settle();

        ChooseType(window, "number");
        window.Find<Control>("PromptOverlay").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<TextBlock>("PromptTitle").Text.ShouldBe("Replace value with the default for number?");
        window.Click(window.Find<Button>("KeepButton"));
        Bytes(viewModel).ShouldBe(before);
        window.Find<ComboBox>("TypeBox").SelectedItem.ShouldBeOfType<TypeChoice>().Value.ShouldBe("boolean");

        ChooseType(window, "number");
        window.Click(window.Find<Button>("DiscardButton"));

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.SetTypeAndValue("flag", "number", "0"), Types));
    });

    [Fact]
    public Task A_description_typed_after_a_rename_that_is_still_pending_is_written_to_the_renamed_token() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.Find<TextBox>("DescriptionBox").Focus();
        Ui.Settle();

        // Leaving the name box renames, which lists the alias Enemy.Run first; Enter applies it.
        viewModel.IsPromptOpen.ShouldBeTrue();
        window.PressKey(Key.Enter);
        window.Type(window.Find<TextBox>("DescriptionBox"), "Walk");
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();

        Bytes(viewModel).ShouldBe(Expected((document, set) =>
        {
            set.Rename("Enemy.Speed", "Pace").Error.ShouldBeNull();
            return document.SetDescription("Enemy.Pace", "Walk");
        }));
    });

    [Fact]
    public Task A_second_rename_in_the_same_box_renames_the_renamed_token() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var name = window.Find<TextBox>("RenameBox");

        // Each rename lists the alias Enemy.Run first; Enter applies it.
        window.Type(name, "Pace");
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();
        window.PressKey(Key.Enter);
        window.Type(name, "Stride");
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();
        window.PressKey(Key.Enter);

        viewModel.Editor.Select("Enemy.Stride").ShouldBeTrue();
    });

    [Fact]
    public Task A_value_edit_while_the_description_box_is_being_typed_in_keeps_the_typed_text() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var box = window.Find<TextBox>("DescriptionBox");

        window.Type(box, "Typed, not yet written");
        viewModel.CommitTypedValue("Enemy.Speed", 130.0).ShouldBeTrue();
        Ui.Settle();

        box.Text.ShouldBe("Typed, not yet written");
        window.Find<TextBox>("SearchBox").Focus();
        Ui.Settle();
        Bytes(viewModel).ShouldBe(Expected((document, _) =>
        {
            document.SetValue("Enemy.Speed", 130.0).Error.ShouldBeNull();
            return document.SetDescription("Enemy.Speed", "Typed, not yet written");
        }));
    });

    [Fact]
    public Task A_commit_for_a_token_that_is_gone_says_so_in_a_toast() => Headless.Run(async () =>
    {
        var (viewModel, _) = await OpenAsync();

        viewModel.CommitDescriptionAt("Enemy.Gone", "text").ShouldBeFalse();

        viewModel.Toasts.Items.ShouldContain(t => t.IsWarning && t.Message.Contains("Enemy.Gone", System.StringComparison.Ordinal));
    });

    [Theory]
    [InlineData("HexBox", "#9C1234", "#9c1234")]
    [InlineData("Component0Field", "200", "#c80606")]
    [InlineData("AlphaField", "50", "#9c060680")]
    public Task An_edit_of_a_color_written_as_a_hex_string_keeps_it_a_hex_string(string field, string text, string expected) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync("""{ "c": { "$type": "color", "$value": "#9c0606" } }""");
        viewModel.Editor.Select("c");
        Ui.Settle();
        var editor = window.Find<ContentControl>("ValueEditorHost").Content.ShouldBeOfType<ColorEditor>();

        window.Type(editor.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == field || b.FindAncestorOfType<NumberField>()?.Name == field), text);
        window.PressKey(Key.Enter);
        Ui.Settle();

        Encoding.UTF8.GetString(Bytes(viewModel)).ShouldBe("{ \"c\": { \"$type\": \"color\", \"$value\": \"" + expected + "\" } }");
    });
}

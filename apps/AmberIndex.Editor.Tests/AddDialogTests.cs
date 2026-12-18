using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The add dialog: a name, a type from the official list, the type's form editor with a default value (or an alias),
/// and a description; the library's refusal shown inline.
/// </summary>
public sealed class AddDialogTests
{
    private static async Task<(MainViewModel ViewModel, MainWindow Window)> OpenAsync()
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        return (viewModel, window);
    }

    private static byte[] Bytes(MainViewModel viewModel) => viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    private static byte[] Expected(System.Func<TokenDocument, TokenEditResult> edit)
    {
        var document = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        edit(document).Error.ShouldBeNull();
        return document.ToUtf8Bytes();
    }

    private static void ChooseType(MainWindow window, string? type)
    {
        var types = window.Find<ComboBox>("AddTypeBox");
        types.SelectedItem = types.Items.OfType<TypeChoice>().Single(c => c.Value == type);
        Ui.Settle();
    }

    [Fact]
    public Task The_add_button_opens_the_dialog_and_a_typed_token_is_added_with_its_default_value() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("color.accent");
        Ui.Settle();

        window.Click(window.Find<Button>("AddButton"));
        window.Find<Control>("AddOverlay").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<TextBox>("AddNameBox").IsFocused.ShouldBeTrue();
        window.KeyTextInput("Tint");
        ChooseType(window, "color");
        window.Find<ContentControl>("AddValueHost").Content.ShouldBeOfType<ColorEditor>();
        window.Click(window.Find<Button>("AddConfirmButton"));

        var json = TypedValues.ToJson(TypedValues.Read("color", TypedValues.DefaultJson("color")!)!);
        Bytes(viewModel).ShouldBe(Expected(document => document.AddToken("color.Tint", "color", json, null)));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("color.Tint");
        window.Find<Control>("AddOverlay").IsVisible.ShouldBeFalse();
    });

    [Fact]
    public Task The_add_dialog_opened_again_in_a_group_with_no_type_shows_the_type_it_starts_with() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy");
        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();
        viewModel.CloseAdd();
        viewModel.Editor.Select("color");
        Ui.Settle();

        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();

        // The first opening's list began with Inherit (number); this one starts at the last type used.
        window.Find<ComboBox>("AddTypeBox").SelectedItem.ShouldBeOfType<TypeChoice>().Value.ShouldBe("number");
    });

    [Fact]
    public Task A_token_in_a_typed_group_inherits_its_type_and_takes_the_value_typed_into_its_editor() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy");
        Ui.Settle();

        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();
        window.Find<ComboBox>("AddTypeBox").SelectedItem.ShouldBeOfType<TypeChoice>().Value.ShouldBeNull();
        window.Type(window.Find<TextBox>("AddNameBox"), "Jump");
        var number = window.Find<ContentControl>("AddValueHost").Content.ShouldBeOfType<NumberEditor>();
        window.Type(number.Field.TextBox, "300");
        window.Type(window.Find<TextBox>("AddDescriptionBox"), "Jump height");
        window.PressKey(Key.Enter);

        Bytes(viewModel).ShouldBe(Expected(document => document.AddToken("Enemy.Jump", null, "300", "Jump height")));
    });

    [Fact]
    public Task An_alias_can_be_picked_as_the_new_token_s_value() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();

        window.Type(window.Find<TextBox>("AddNameBox"), "Chase");
        window.Click(window.Find<RadioButton>("AddAliasMode"));
        var picker = window.Find<AliasPicker>("AddAliasPicker");
        window.Type(picker.SearchBox, "Speed");
        window.PressKey(Key.Enter);
        viewModel.AddAliasTarget.ShouldBe("Enemy.Speed");
        window.Click(window.Find<Button>("AddConfirmButton"));

        Bytes(viewModel).ShouldBe(Expected(document => document.AddToken("Enemy.Chase", null, "\"{Enemy.Speed}\"", null)));
    });

    [Fact]
    public Task A_refused_add_keeps_the_dialog_open_and_shows_the_library_s_reason() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();

        window.Type(window.Find<TextBox>("AddNameBox"), "Speed");
        window.Click(window.Find<Button>("AddConfirmButton"));

        Bytes(viewModel).ShouldBe(before);
        window.Find<Control>("AddOverlay").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<TextBlock>("AddMessageText").Text.ShouldBe(viewModel.Editor.EditMessage);
    });

    [Fact]
    public Task Add_group_adds_an_empty_group_and_Escape_closes_the_dialog() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();

        viewModel.OpenAdd(group: true, parentPath: string.Empty);
        Ui.Settle();
        window.Find<ComboBox>("AddTypeBox").IsEffectivelyVisible.ShouldBeFalse();
        window.Type(window.Find<TextBox>("AddNameBox"), "Water");
        window.Click(window.Find<Button>("AddConfirmButton"));
        Bytes(viewModel).ShouldBe(Expected(document => document.AddGroup("Water")));

        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();
        window.PressKey(Key.Escape);
        viewModel.IsAddOpen.ShouldBeFalse();
    });


    [Fact]
    public Task Raw_json_typed_before_choosing_a_type_with_a_form_is_not_written() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();

        viewModel.OpenAdd(group: false, parentPath: string.Empty);
        Ui.Settle();
        window.Type(window.Find<TextBox>("AddNameBox"), "Lives");
        ChooseType(window, null);
        window.Type(window.Find<TextBox>("AddValueBox"), "\"three\"");
        ChooseType(window, "number");
        window.Click(window.Find<Button>("AddConfirmButton"));

        Bytes(viewModel).ShouldBe(Expected(document => document.AddToken("Lives", "number", "0", null)));
    });

    [Fact]
    public Task Escape_in_the_alias_search_clears_it_before_it_closes_the_dialog() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy");
        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();
        window.Click(window.Find<RadioButton>("AddAliasMode"));
        var picker = window.Find<AliasPicker>("AddAliasPicker");
        window.Type(picker.SearchBox, "Sp");

        window.PressKey(Key.Escape);
        viewModel.IsAddOpen.ShouldBeTrue();
        picker.SearchBox.Text.ShouldBeNullOrEmpty();

        window.PressKey(Key.Escape);
        viewModel.IsAddOpen.ShouldBeFalse();
    });

    [Fact]
    public Task Escape_with_the_type_list_open_closes_the_list_not_the_dialog() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.OpenAdd(group: false, parentPath: string.Empty);
        Ui.Settle();
        var types = window.Find<ComboBox>("AddTypeBox");
        types.Focus();
        types.IsDropDownOpen = true;
        Ui.Settle();

        window.PressKey(Key.Escape);

        viewModel.IsAddOpen.ShouldBeTrue();
        types.IsDropDownOpen.ShouldBeFalse();
    });
}

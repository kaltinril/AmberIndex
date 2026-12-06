using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The standard commands wired into the view: undo and redo from the toolbar and the keyboard, the command palette, Go
/// to token, and the window title's unsaved mark.
/// </summary>
public sealed class CommandWiringTests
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

    private static void FocusTree(MainWindow window, MainViewModel viewModel)
    {
        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        window.Find<ListBox>("TokenTree").ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull().Focus();
        Ui.Settle();
    }

    [Fact]
    public Task Undo_and_redo_run_from_the_toolbar_and_the_keyboard_and_their_tooltips_name_the_step() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        var after = Bytes(viewModel);
        Ui.Settle();
        var undo = window.Find<Button>("UndoButton");
        ToolTip.GetTip(undo).ShouldBe("Undo edit Enemy.Speed (Ctrl+Z)");

        window.Click(undo);
        Bytes(viewModel).ShouldBe(before);
        ToolTip.GetTip(window.Find<Button>("RedoButton")).ShouldBe("Redo edit Enemy.Speed (Ctrl+Y)");

        FocusTree(window, viewModel);
        window.PressKey(Key.Y, RawInputModifiers.Control);
        Bytes(viewModel).ShouldBe(after);

        window.PressKey(Key.Z, RawInputModifiers.Control);
        Bytes(viewModel).ShouldBe(before);
        undo.IsEffectivelyEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task The_command_palette_opens_with_Ctrl_Shift_P_and_runs_the_command_chosen() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        FocusTree(window, viewModel);

        window.PressKey(Key.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        var palette = window.Find<CommandPalette>("Palette");
        palette.IsOpen.ShouldBeTrue();
        window.KeyTextInput("Expand all");
        Ui.Settle();
        window.PressKey(Key.Enter);

        palette.IsOpen.ShouldBeFalse();
        viewModel.Editor.Roots.ShouldAllBe(group => group.IsExpanded);
    });

    [Fact]
    public Task The_palette_button_opens_the_palette_and_Escape_closes_it() => Headless.Run(async () =>
    {
        var (_, window) = await OpenAsync();

        window.Click(window.Find<Button>("PaletteButton"));
        window.Find<CommandPalette>("Palette").IsOpen.ShouldBeTrue();

        window.PressKey(Key.Escape);
        window.Find<CommandPalette>("Palette").IsOpen.ShouldBeFalse();
    });

    [Fact]
    public Task Go_to_token_lists_every_token_with_its_type_and_selects_the_one_chosen() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        FocusTree(window, viewModel);

        window.PressKey(Key.P, RawInputModifiers.Control);
        var palette = window.Find<CommandPalette>("Palette");
        palette.IsOpen.ShouldBeTrue();
        palette.Model.ShouldNotBeNull().Results.Select(r => r.Title).ShouldBe(["Enemy.Speed", "Enemy.Spread", "Enemy.Run", "color.accent"]);
        window.KeyTextInput("accent");
        Ui.Settle();
        window.PressKey(Key.Enter);

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("color.accent");
    });

    [Fact]
    public Task Every_standard_command_is_registered() => Headless.Run(async () =>
    {
        var (_, window) = await OpenAsync();
        var view = window.Find<ListBox>("TokenTree").FindLogicalAncestorOfType<MainView>().ShouldNotBeNull();

        var ids = view.Commands.ShouldNotBeNull().Commands.Select(c => c.Id).ToList();

        foreach (var command in StandardCommand.All)
        {
            ids.ShouldContain(command.Id);
        }
    });

    [Fact]
    public Task The_window_title_marks_unsaved_changes() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        window.Title.ShouldBe("game.tokens.json - AmberIndex Editor");

        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Title.ShouldBe("game.tokens.json* - AmberIndex Editor");
        viewModel.WindowTitle.ShouldBe("game.tokens.json* - AmberIndex Editor");
    });

    [Fact]
    public Task With_no_file_the_title_is_the_product_name() => Headless.Run(() =>
    {
        var window = Ui.ShowWindow(new MainViewModel(new FakeFileAccess()), Ui.Shell());

        window.Title.ShouldBe("AmberIndex Editor");
    });

    [Fact]
    public Task Saving_says_so_in_a_toast_and_a_failed_save_says_why() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("SaveButton"));
        viewModel.Toasts.Items.ShouldContain(t => t.IsSuccess && t.Message == "Saved game.tokens.json");

        viewModel.Editor.EditValue("150").ShouldBeTrue();
        files.SaveFailure = new System.IO.IOException("The disk is full.");
        window.Click(window.Find<Button>("SaveButton"));
        viewModel.Toasts.Items.ShouldContain(t => t.IsError && t.Message == "Could not save: The disk is full.");
    });


    [Fact]
    public Task Editing_shortcuts_do_nothing_behind_the_add_dialog() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        var edited = Bytes(viewModel);

        viewModel.OpenAdd(group: false, parentPath: null);
        Ui.Settle();
        window.Find<Button>("AddCancelButton").Focus();
        window.PressKey(Key.Delete);
        window.PressKey(Key.Z, RawInputModifiers.Control);
        window.PressKey(Key.D, RawInputModifiers.Control);

        Bytes(viewModel).ShouldBe(edited);
        viewModel.IsAddOpen.ShouldBeTrue();
    });

    [Fact]
    public Task Editing_shortcuts_do_nothing_behind_the_unsaved_changes_prompt() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        var edited = Bytes(viewModel);

        window.Click(window.Find<Button>("CloseButton"));
        viewModel.IsPromptOpen.ShouldBeTrue();
        window.PressKey(Key.Delete);
        window.PressKey(Key.Z, RawInputModifiers.Control);

        Bytes(viewModel).ShouldBe(edited);
        viewModel.IsPromptOpen.ShouldBeTrue();
    });
}

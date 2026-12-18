using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The token tree's conveniences: the context menu, inline rename, dragging rows into groups, the filter chips, Delete
/// with an Undo toast, and group token counts.
/// </summary>
public sealed class TreeInteractionTests
{
    private static async Task<(MainViewModel ViewModel, MainWindow Window)> OpenAsync(string json = Fixtures.Game)
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", json));
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        return (viewModel, window);
    }

    private static byte[] Expected(System.Func<TokenDocument, TokenSet, TokenEditResult> edit)
    {
        var document = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        var set = new TokenSet();
        set.AddLayer(document);
        edit(document, set).Error.ShouldBeNull();
        return document.ToUtf8Bytes();
    }

    private static byte[] Bytes(MainViewModel viewModel) => viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    private static void FocusSelectedRow(MainWindow window, MainViewModel viewModel)
    {
        window.Find<ListBox>("TokenTree").ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull().Focus();
        Ui.Settle();
    }

    private static MenuItem MenuItem(MainWindow window, string header) =>
        window.Find<ListBox>("TokenTree").ContextMenu.ShouldNotBeNull().Items.OfType<MenuItem>().Single(i => (string?)i.Header == header);

    [Fact]
    public Task The_context_menu_offers_the_row_commands_with_their_shortcuts() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        var headers = window.Find<ListBox>("TokenTree").ContextMenu.ShouldNotBeNull().Items.OfType<MenuItem>().Select(i => (string?)i.Header).ToList();

        headers.ShouldBe(
        [
            "Rename", "Duplicate", "Delete", "Copy path", "Copy as alias", "Copy value", "Add token here", "Add group here", "Move to...",
            "Expand all", "Collapse all",
        ]);
        MenuItem(window, "Rename").InputGesture.ShouldBe(new KeyGesture(Key.F2));
        MenuItem(window, "Duplicate").InputGesture.ShouldBe(new KeyGesture(Key.D, KeyModifiers.Control));
    });

    [Fact]
    public Task Duplicate_from_the_context_menu_writes_the_bytes_of_Duplicate_and_says_so() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        MenuItem(window, "Duplicate").Command.ShouldNotBeNull().Execute(null);
        Ui.Settle();

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.Duplicate("Enemy.Speed", "Speed copy")));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed copy");
        viewModel.Toasts.Items.ShouldContain(t => t.Message.Contains("Duplicated", System.StringComparison.Ordinal));
    });

    [Fact]
    public Task Copy_as_alias_puts_the_curly_brace_reference_on_the_clipboard() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        MenuItem(window, "Copy as alias").Command.ShouldNotBeNull().Execute(null);
        Ui.Settle();

        viewModel.LastCopied.ShouldBe("{Enemy.Speed}");
        viewModel.Toasts.Items.ShouldContain(t => t.Message.Contains("{Enemy.Speed}", System.StringComparison.Ordinal));
    });

    [Fact]
    public Task F2_renames_in_place_Enter_commits_and_Escape_cancels() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        FocusSelectedRow(window, viewModel);

        window.PressKey(Key.F2);
        var box = InlineRenameBox(window);
        box.Text.ShouldBe("Speed");
        window.Type(box, "Pace");
        window.PressKey(Key.Enter);

        // Enemy.Run names it, so the rename lists that alias first; Enter applies it.
        viewModel.IsPromptOpen.ShouldBeTrue();
        window.PressKey(Key.Enter);

        Bytes(viewModel).ShouldBe(Expected((_, set) => set.Rename("Enemy.Speed", "Pace")));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");
        var renamed = Bytes(viewModel);

        FocusSelectedRow(window, viewModel);
        window.PressKey(Key.F2);
        window.Type(InlineRenameBox(window), "Other");
        window.PressKey(Key.Escape);

        Bytes(viewModel).ShouldBe(renamed);
        window.Find<ListBox>("TokenTree").GetVisualDescendants().OfType<TextBox>().Where(b => b.Name == "InlineRename").ShouldAllBe(b => !b.IsEffectivelyVisible);
    });

    [Fact]
    public Task Dragging_a_row_onto_a_group_moves_it_there() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("color.accent");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");

        window.DragTo(MainViewTests.TreeLabel(tree, "accent"), MainViewTests.TreeLabel(tree, "Enemy"));

        Bytes(viewModel).ShouldBe(Expected((_, set) => set.Move("color.accent", "Enemy")));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.accent");
        viewModel.Toasts.Items.ShouldContain(t => t.HasAction && t.Message.Contains("Moved", System.StringComparison.Ordinal));
        window.Find<Control>("DropIndicator").IsVisible.ShouldBeFalse();
    });

    [Fact]
    public Task A_drag_shorter_than_the_threshold_is_a_click_not_a_move() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("color.accent");
        Ui.Settle();

        window.DragBy(MainViewTests.TreeLabel(window.Find<ListBox>("TokenTree"), "accent"), 2, 1);

        Bytes(viewModel).ShouldBe(before);
    });

    [Fact]
    public Task The_filter_chips_narrow_the_tree_and_show_the_match_count() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var tree = window.Find<ListBox>("TokenTree");

        window.Click(window.Find<ToggleButton>("DeprecatedChip"));
        MainViewTests.TreeNames(tree).ShouldBe(["Enemy", "Spread"]);
        window.Find<TextBlock>("MatchCountText").Text.ShouldBe("1 match");

        window.Click(window.Find<ToggleButton>("DeprecatedChip"));
        window.Find<ComboBox>("TypeFilterBox").SelectedItem = "color";
        Ui.Settle();
        MainViewTests.TreeNames(tree).ShouldBe(["color", "accent"]);

        window.Click(window.Find<Button>("ClearFilterButton"));
        viewModel.Editor.IsFilterActive.ShouldBeFalse();
    });

    [Fact]
    public Task Typing_in_the_search_box_filters_and_Ctrl_F_focuses_it() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        FocusSelectedRow(window, viewModel);

        window.PressKey(Key.F, RawInputModifiers.Control);
        var search = window.Find<TextBox>("SearchBox");
        search.IsFocused.ShouldBeTrue();
        window.KeyTextInput("accent");
        Ui.Settle();

        viewModel.Editor.FilterText.ShouldBe("accent");
        MainViewTests.TreeNames(window.Find<ListBox>("TokenTree")).ShouldBe(["color", "accent"]);
    });

    [Fact]
    public Task Delete_removes_the_row_and_its_toast_s_Undo_puts_the_bytes_back() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();
        FocusSelectedRow(window, viewModel);

        window.PressKey(Key.Delete);

        Bytes(viewModel).ShouldBe(Expected((document, _) => document.Delete("Enemy.Spread")));
        var toast = viewModel.Toasts.Items.Single(t => t.HasAction);
        toast.ActionText.ShouldBe("Undo");
        toast.RunAction();
        Ui.Settle();

        Bytes(viewModel).ShouldBe(before);
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Spread");
    });

    [Fact]
    public Task A_refused_delete_says_why_in_a_warning_toast() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        FocusSelectedRow(window, viewModel);

        window.PressKey(Key.Delete);

        Bytes(viewModel).ShouldBe(before);
        viewModel.Toasts.Items.ShouldContain(t => t.IsWarning && t.Message == viewModel.Editor.EditMessage);
    });

    [Fact]
    public Task Group_rows_show_how_many_tokens_they_hold() => Headless.Run(async () =>
    {
        var (_, window) = await OpenAsync();

        var counts = window.Find<ListBox>("TokenTree").GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Name == "TokenCountText" && t.IsEffectivelyVisible).Select(t => t.Text).ToList();

        counts.ShouldBe(["3", "1"]);
    });

    private static TextBox InlineRenameBox(MainWindow window) =>
        window.Find<ListBox>("TokenTree").GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "InlineRename" && b.IsEffectivelyVisible);


    [Fact]
    public Task Clicking_away_from_an_inline_rename_leaves_the_keyboard_where_it_went() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        FocusSelectedRow(window, viewModel);
        window.PressKey(Key.F2);

        window.Click(window.Find<TextBox>("SearchBox"));

        window.Find<TextBox>("SearchBox").IsFocused.ShouldBeTrue();
    });

    [Fact]
    public Task An_inline_rename_whose_row_scrolls_away_is_written_not_lost() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(MainViewTests.BigFile(500));
        viewModel.Editor.Select("Big.t300");
        Ui.Settle();
        FocusSelectedRow(window, viewModel);
        window.PressKey(Key.F2);
        InlineRenameBox(window).Text = "renamed";

        var tree = window.Find<ListBox>("TokenTree");
        tree.ScrollIntoView(viewModel.Editor.VisibleNodes[1]);
        Ui.Settle();

        viewModel.Editor.Select("Big.renamed").ShouldBeTrue();
    });

    [Fact]
    public Task A_toast_s_Undo_undoes_only_its_own_step() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();
        viewModel.DeleteSelected().ShouldBeTrue();
        var first = viewModel.Toasts.Items.Single(t => t.HasAction);
        viewModel.Undo().ShouldBeTrue();
        viewModel.Editor.Select("Enemy.Spread");
        viewModel.DeleteSelected().ShouldBeTrue();
        var deletedAgain = Bytes(viewModel);

        first.RunAction();
        Ui.Settle();

        Bytes(viewModel).ShouldBe(deletedAgain);
        viewModel.Toasts.Items.ShouldContain(t => t.IsWarning);
    });
}

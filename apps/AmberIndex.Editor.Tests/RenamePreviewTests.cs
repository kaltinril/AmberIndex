using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// T19.6.3 through the view: a rename or move that rewrites references elsewhere first lists them in a card (Apply or
/// Cancel, Enter or Escape); one that rewrites none applies at once, and a refused one says why as before.
/// </summary>
public sealed class RenamePreviewTests
{
    private const string Hard = """
        {
          "Enemy": { "Dash": { "$value": "{Enemy.Speed}" } }
        }
        """;

    // Speed can move into Boss: both groups give it the number type.
    private const string TwoGroups = """
        {
          "Enemy": { "$type": "number", "Speed": { "$value": 120 }, "Run": { "$value": "{Enemy.Speed}" } },
          "Boss": { "$type": "number", "Hp": { "$value": 5 } }
        }
        """;

    private static async Task<(MainViewModel ViewModel, MainWindow Window)> OpenAsync(FakeFileAccess? files = null, bool stack = false, string json = Fixtures.Game)
    {
        var viewModel = new MainViewModel(files ?? new FakeFileAccess().Returns("game.tokens.json", json));
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        (await viewModel.OpenAsync()).ShouldBeTrue();
        if (stack)
        {
            (await viewModel.AddLayerAsync()).ShouldBeTrue();
        }

        Ui.Settle();
        return (viewModel, window);
    }

    private static byte[] Expected(System.Func<TokenSet, TokenEditResult> edit, string json = Fixtures.Game)
    {
        var document = TokenDocument.Load(Encoding.UTF8.GetBytes(json));
        var set = new TokenSet();
        set.AddLayer(document);
        edit(set).Error.ShouldBeNull();
        return document.ToUtf8Bytes();
    }

    private static byte[] Bytes(MainViewModel viewModel) => viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    private static string[] CardRows(MainWindow window) =>
        window.Find<ItemsControl>("PromptRewrites").GetVisualDescendants().OfType<Control>()
            .Where(c => c.Name == "RewriteRow").Select(c => Avalonia.Automation.AutomationProperties.GetName(c) ?? string.Empty).ToArray();

    [Fact]
    public Task A_rename_in_the_name_box_that_rewrites_an_alias_lists_it_and_Enter_applies_it_as_one_undo_step() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeTrue();
        Bytes(viewModel).ShouldBe(before);
        window.Find<TextBlock>("PromptTitle").Text.ShouldBe("Rename Enemy.Speed to Enemy.Pace?");
        CardRows(window).ShouldBe(["Enemy.Run, $value, \"{Enemy.Speed}\" becomes \"{Enemy.Pace}\""]);
        window.Find<Button>("DiscardButton").IsFocused.ShouldBeTrue();

        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeFalse();
        Bytes(viewModel).ShouldBe(Expected(set => set.Rename("Enemy.Speed", "Pace")));
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");
        viewModel.Editor.UndoDescription.ShouldBe("Undo rename Enemy.Speed");
        viewModel.Editor.Undo().ShouldBeTrue();
        Bytes(viewModel).ShouldBe(before);
    });

    [Fact]
    public Task Escape_cancels_the_rename_and_the_name_box_shows_the_name_again() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.PressKey(Key.Enter);
        window.PressKey(Key.Escape);

        viewModel.IsPromptOpen.ShouldBeFalse();
        Bytes(viewModel).ShouldBe(before);
        viewModel.Editor.CanUndo.ShouldBeFalse();
        window.Find<TextBox>("RenameBox").Text.ShouldBe("Speed");
    });

    [Fact]
    public Task Enter_on_the_focused_Cancel_cancels_the_rename() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.PressKey(Key.Enter);
        viewModel.IsPromptOpen.ShouldBeTrue();
        window.Find<Button>("KeepButton").Focus(NavigationMethod.Tab).ShouldBeTrue();
        Ui.Settle();

        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeFalse();
        Bytes(viewModel).ShouldBe(before);
        viewModel.Editor.CanUndo.ShouldBeFalse();
    });

    [Fact]
    public Task F2_rename_of_a_referenced_token_asks_and_Apply_renames_it() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        window.Find<ListBox>("TokenTree").ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull().Focus();
        Ui.Settle();

        window.PressKey(Key.F2);
        window.Type(window.Find<ListBox>("TokenTree").GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "InlineRename" && b.IsEffectivelyVisible), "Pace");
        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeTrue();
        window.Click(window.Find<Button>("DiscardButton"));

        Bytes(viewModel).ShouldBe(Expected(set => set.Rename("Enemy.Speed", "Pace")));
    });

    [Fact]
    public Task A_rename_that_rewrites_nothing_applies_at_once_and_a_refused_one_says_why_without_a_card() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Cone");
        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeFalse();
        Bytes(viewModel).ShouldBe(Expected(set => set.Rename("Enemy.Spread", "Cone")));
        var renamed = Bytes(viewModel);

        window.Type(window.Find<TextBox>("RenameBox"), "Run");
        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeFalse();
        Bytes(viewModel).ShouldBe(renamed);
        viewModel.Toasts.Items.ShouldContain(t => t.IsWarning && t.Message.Contains("Run", System.StringComparison.Ordinal));
    });

    [Fact]
    public Task Dragging_a_referenced_token_into_a_group_asks_first() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(json: TwoGroups);
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");

        window.DragTo(MainViewTests.TreeLabel(tree, "Speed"), MainViewTests.TreeLabel(tree, "Boss"));

        viewModel.IsPromptOpen.ShouldBeTrue();
        window.Find<TextBlock>("PromptTitle").Text.ShouldBe("Move Enemy.Speed into Boss?");
        CardRows(window).ShouldBe(["Enemy.Run, $value, \"{Enemy.Speed}\" becomes \"{Boss.Speed}\""]);
        Bytes(viewModel).ShouldBe(before);

        window.PressKey(Key.Enter);

        Bytes(viewModel).ShouldBe(Expected(set => set.Move("Enemy.Speed", "Boss"), TwoGroups));
        viewModel.Toasts.Items.ShouldContain(t => t.HasAction && t.Message.Contains("Moved", System.StringComparison.Ordinal));
    });

    [Fact]
    public Task Move_to_from_the_palette_asks_first_and_Cancel_keeps_the_file() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(json: TwoGroups);
        var before = Bytes(viewModel);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var commands = window.GetVisualDescendants().OfType<MainView>().Single().Commands.ShouldNotBeNull();

        commands.Find("edit.moveTo").ShouldNotBeNull().Execute();
        Ui.Settle();
        window.KeyTextInput("Boss");
        window.PressKey(Key.Enter);

        viewModel.IsPromptOpen.ShouldBeTrue();
        window.Click(window.Find<Button>("KeepButton"));

        viewModel.IsPromptOpen.ShouldBeFalse();
        Bytes(viewModel).ShouldBe(before);
    });

    [Fact]
    public Task In_a_stack_each_rewrite_names_its_layer() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game, "game").Returns("hard.tokens.json", Hard, "hard");
        var (viewModel, window) = await OpenAsync(files, stack: true);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.PressKey(Key.Enter);

        CardRows(window).ShouldBe(
        [
            "Enemy.Run, $value, in game.tokens.json, \"{Enemy.Speed}\" becomes \"{Enemy.Pace}\"",
            "Enemy.Dash, $value, in hard.tokens.json, \"{Enemy.Speed}\" becomes \"{Enemy.Pace}\"",
        ]);
        window.PressKey(Key.Enter);

        viewModel.Editor.Layers.ShouldAllBe(layer => layer.IsDirty);
    });
}

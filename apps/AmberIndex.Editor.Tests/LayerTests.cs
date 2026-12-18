using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// F19.2 through the view: the layers list above the tree (only with two or more files), the inspector's layer section,
/// the layer filter chip, the layer commands in the toolbar and the palette, and the problems naming their file.
/// </summary>
public sealed class LayerTests
{
    private const string Hard = """
        {
          "Enemy": {
            "Speed": { "$value": 150 },
            "Rage": { "$value": "{Enemy.Missing}" }
          }
        }
        """;

    private static FakeFileAccess Files() => new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game, "game").Returns("hard.tokens.json", Hard, "hard");

    private static async Task<(MainViewModel ViewModel, MainWindow Window, FakeFileAccess Files)> StackAsync(FakeFileAccess? files = null)
    {
        files ??= Files();
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        (await viewModel.OpenAsync()).ShouldBeTrue();
        (await viewModel.AddLayerAsync()).ShouldBeTrue();
        Ui.Settle();
        return (viewModel, window, files);
    }

    private static Control Row(MainWindow window, int index) =>
        window.Find<ListBox>("LayerList").ContainerFromIndex(index).ShouldNotBeNull();

    private static T Part<T>(Control row, string name)
        where T : Control => row.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    [Fact]
    public Task With_one_file_open_there_is_no_layers_list_layer_filter_or_layer_section() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(Files());
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        await viewModel.OpenAsync();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Find<Control>("LayersPanel").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<ComboBox>("LayerFilterBox").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<Control>("LayerSection").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<Control>("LayerCountPill").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<Button>("AddLayerButton").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<TextBlock>("NoProblemsText").Text.ShouldBe("The file has no errors or warnings.");
        viewModel.WindowTitle.ShouldBe("game.tokens.json - AmberIndex Editor");
    });

    [Fact]
    public Task The_layers_list_shows_the_top_layer_first_with_its_marks_and_the_title_counts_the_layers() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();

        window.Find<Control>("LayersPanel").IsEffectivelyVisible.ShouldBeTrue();
        var top = Row(window, 0);
        var bottom = Row(window, 1);
        Part<TextBlock>(top, "LayerName").Text.ShouldBe("hard.tokens.json");
        Part<TextBlock>(bottom, "LayerName").Text.ShouldBe("game.tokens.json");
        Part<Border>(top, "ActiveMark").IsEffectivelyVisible.ShouldBeTrue();
        Part<Border>(bottom, "ActiveMark").IsEffectivelyVisible.ShouldBeFalse();
        Part<Button>(top, "LayerUpButton").IsEffectivelyEnabled.ShouldBeFalse();
        Part<Button>(bottom, "LayerDownButton").IsEffectivelyEnabled.ShouldBeFalse();
        ControlAutomationPeer.CreatePeerForElement(top).GetName().ShouldBe("hard.tokens.json, layer, active");
        ControlAutomationPeer.CreatePeerForElement(Part<Button>(bottom, "LayerRemoveButton")).GetName().ShouldBe("Remove game.tokens.json from the stack");
        ControlAutomationPeer.CreatePeerForElement(Part<Button>(bottom, "LayerUpButton")).GetName().ShouldBe("Move game.tokens.json up");
        window.Find<TextBlock>("LayerCountText").Text.ShouldBe("2 layers");
        window.Find<TextBlock>("FileNameText").Text.ShouldBe("hard.tokens.json");
        viewModel.WindowTitle.ShouldBe("hard.tokens.json (2 layers) - AmberIndex Editor");

        viewModel.Editor.Select("Enemy.Spread");
        viewModel.Editor.EditValue("0.5").ShouldBeTrue();
        Ui.Settle();

        Part<Ellipse>(bottom, "LayerDirtyMarker").IsEffectivelyVisible.ShouldBeTrue();
        Part<Ellipse>(top, "LayerDirtyMarker").IsEffectivelyVisible.ShouldBeFalse();
        viewModel.WindowTitle.ShouldBe("hard.tokens.json* (2 layers) - AmberIndex Editor");
    });

    [Fact]
    public Task Clicking_a_row_makes_its_layer_active_and_adds_go_there() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();

        window.Click(Part<TextBlock>(Row(window, 1), "LayerName"));

        viewModel.Editor.ActiveLayer.ShouldBeSameAs(viewModel.Editor.Layers[0]);
        window.Find<TextBlock>("FileNameText").Text.ShouldBe("game.tokens.json");
        viewModel.Editor.Select("Enemy");
        viewModel.AddTarget.ShouldBe("Into Enemy in game.tokens.json");
    });

    // The rows stay when another layer becomes active, so their screen reader names must follow it.
    [Fact]
    public Task A_screen_reader_hears_active_on_the_active_layer_s_row_only() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();
        var (top, bottom) = (Row(window, 0), Row(window, 1));

        window.Click(Part<TextBlock>(bottom, "LayerName"));
        Ui.Settle();

        Row(window, 1).ShouldBeSameAs(bottom);
        ControlAutomationPeer.CreatePeerForElement(top).GetName().ShouldBe("hard.tokens.json, layer");
        ControlAutomationPeer.CreatePeerForElement(bottom).GetName().ShouldBe("game.tokens.json, base layer, active");
        viewModel.Editor.ActiveLayer.ShouldBeSameAs(viewModel.Editor.Layers[0]);
    });

    [Fact]
    public Task The_arrow_buttons_reorder_the_stack_and_the_shown_value_follows() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();
        viewModel.Editor.GetShownValue("Enemy.Speed").ShouldBe("150");

        window.Click(Part<Button>(Row(window, 0), "LayerDownButton"));

        viewModel.Editor.Layers.Select(l => l.FileName).ShouldBe(["hard.tokens.json", "game.tokens.json"]);
        viewModel.Editor.GetShownValue("Enemy.Speed").ShouldBe("120");
        Part<TextBlock>(Row(window, 0), "LayerName").Text.ShouldBe("game.tokens.json");

        window.Click(Part<Button>(Row(window, 1), "LayerUpButton"));
        viewModel.Editor.GetShownValue("Enemy.Speed").ShouldBe("150");
    });

    [Fact]
    public Task Removing_a_dirty_layer_asks_and_a_clean_one_goes_at_once() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("160").ShouldBeTrue();
        Ui.Settle();

        window.Click(Part<Button>(Row(window, 0), "LayerRemoveButton"));
        window.Find<TextBlock>("PromptText").Text.ShouldBe("hard.tokens.json has unsaved changes. Discard them, or keep editing?");
        window.Click(window.Find<Button>("KeepButton"));
        viewModel.Editor.Layers.Count.ShouldBe(2);

        window.Click(Part<Button>(Row(window, 0), "LayerRemoveButton"));
        window.Click(window.Find<Button>("DiscardButton"));

        viewModel.Editor.Layers.ShouldHaveSingleItem().FileName.ShouldBe("game.tokens.json");
        window.Find<Control>("LayersPanel").IsEffectivelyVisible.ShouldBeFalse();
        viewModel.Toasts.Items.ShouldContain(t => t.Message == "Removed hard.tokens.json from the stack");
    });

    [Fact]
    public Task The_close_prompt_names_every_file_with_unsaved_changes() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("160").ShouldBeTrue();
        viewModel.Editor.Select("Enemy.Spread");
        viewModel.Editor.EditValue("0.5").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("CloseButton"));

        window.Find<TextBlock>("PromptText").Text.ShouldBe("game.tokens.json and hard.tokens.json have unsaved changes. Discard them, or keep editing?");
        window.Click(window.Find<Button>("KeepButton"));
    });

    [Fact]
    public Task The_inspector_names_the_defining_layer_and_the_value_it_overrides() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();

        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Find<Control>("LayerSection").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<TextBlock>("DefiningLayerText").Text.ShouldBe("hard.tokens.json");
        viewModel.OverriddenRows.ShouldBe([new OverriddenRow("game.tokens.json", "120")]);
        window.Find<ItemsControl>("OverriddenList").IsEffectivelyVisible.ShouldBeTrue();

        viewModel.Editor.Select("Enemy.Run");
        Ui.Settle();
        window.Find<TextBlock>("DefiningLayerText").Text.ShouldBe("game.tokens.json");
        window.Find<ItemsControl>("OverriddenList").IsEffectivelyVisible.ShouldBeFalse();

        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        window.Find<Control>("LayerSection").IsEffectivelyVisible.ShouldBeFalse();
    });

    [Fact]
    public Task The_layer_chip_filters_the_tree_to_one_layer() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();
        var chip = window.Find<ComboBox>("LayerFilterBox");
        chip.IsEffectivelyVisible.ShouldBeTrue();
        viewModel.LayerChoices.Select(c => c.Label).ShouldBe([MainViewModel.AllLayers, "hard.tokens.json", "game.tokens.json"]);

        chip.SelectedIndex = 1;
        Ui.Settle();

        viewModel.Editor.FilterLayer.ShouldBeSameAs(viewModel.Editor.Layers[1]);
        viewModel.Editor.FilterMatches.Select(n => n.Path).ShouldBe(["Enemy.Speed", "Enemy.Rage"]);
        window.Find<Button>("ClearFilterButton").IsEffectivelyVisible.ShouldBeTrue();

        window.Click(window.Find<Button>("ClearFilterButton"));
        viewModel.Editor.FilterLayer.ShouldBeNull();
        chip.SelectedItem.ShouldBe(viewModel.LayerChoices[0]);
    });

    [Fact]
    public Task The_layer_commands_are_in_the_toolbar_and_the_palette() => Headless.Run(async () =>
    {
        var files = Files().Returns("boss.tokens.json", """{ "Boss": { "$type": "number", "Hp": { "$value": 900 } } }""");
        var (viewModel, window, _) = await StackAsync(files);
        var view = window.GetVisualDescendants().OfType<MainView>().Single();
        var commands = view.Commands.ShouldNotBeNull();

        window.Click(window.Find<Button>("AddLayerButton"));
        viewModel.Editor.Layers.Select(l => l.FileName).ShouldBe(["game.tokens.json", "hard.tokens.json", "boss.tokens.json"]);

        commands.Find("file.moveLayerUp").ShouldNotBeNull().CanExecute().ShouldBeFalse();
        commands.Find("file.moveLayerDown").ShouldNotBeNull().Execute();
        viewModel.Editor.Layers.Select(l => l.FileName).ShouldBe(["game.tokens.json", "boss.tokens.json", "hard.tokens.json"]);
        commands.Find("file.moveLayerUp").ShouldNotBeNull().CanExecute().ShouldBeTrue();

        commands.Find("file.removeLayer").ShouldNotBeNull().Execute();
        Ui.Settle();
        viewModel.Editor.Layers.Select(l => l.FileName).ShouldBe(["game.tokens.json", "hard.tokens.json"]);
        viewModel.Editor.ActiveLayer.ShouldNotBeNull().FileName.ShouldBe("game.tokens.json");

        var titles = commands.Commands.Where(c => c.ShowInPalette).Select(c => c.Title).ToList();
        titles.ShouldContain("Add layer...");
        titles.ShouldContain("Remove the active layer");
        titles.ShouldContain("Move the active layer up");
        titles.ShouldContain("Move the active layer down");
        ControlAutomationPeer.CreatePeerForElement(window.Find<Button>("AddLayerButton")).GetName().ShouldBe("Add a layer");
    });

    [Fact]
    public Task A_file_already_in_the_stack_is_refused_with_a_warning() => Headless.Run(async () =>
    {
        var files = Files().Returns("game.tokens.json", Fixtures.Game, "game");
        var (viewModel, _, _) = await StackAsync(files);

        (await viewModel.AddLayerAsync()).ShouldBeFalse();

        viewModel.Editor.Layers.Count.ShouldBe(2);
        viewModel.Toasts.Items.ShouldContain(t => t.Kind == ToastKind.Warning && t.Message == "game.tokens.json is already open in this stack.");
    });

    [Fact]
    public Task Problems_name_the_file_they_are_in() => Headless.Run(async () =>
    {
        var (viewModel, window, _) = await StackAsync();

        var problem = viewModel.Problems.ShouldHaveSingleItem();
        problem.FileName.ShouldBe("hard.tokens.json");
        problem.AccessibleName.ShouldContain(" in hard.tokens.json", Case.Sensitive);
        var row = window.Find<ListBox>("ProblemList").ContainerFromIndex(0).ShouldNotBeNull();
        Part<TextBlock>(row, "ProblemFile").IsEffectivelyVisible.ShouldBeTrue();
    });

    [Fact]
    public Task Save_writes_the_dirty_layers_and_says_which() => Headless.Run(async () =>
    {
        var (viewModel, window, files) = await StackAsync();
        viewModel.Editor.Select("Enemy.Spread");
        viewModel.Editor.EditValue("0.5").ShouldBeTrue();

        window.Click(window.Find<Button>("SaveButton"));

        files.SavedFiles.ShouldBe(["game"]);
        viewModel.Toasts.Items.ShouldContain(t => t.Message == "Saved game.tokens.json");
        viewModel.Editor.IsDirty.ShouldBeFalse();
        ToolTip.GetTip(window.Find<Button>("SaveButton")).ShouldNotBeNull().ToString().ShouldNotBeNull().ShouldStartWith("Save every layer", Case.Sensitive);
    });

    [Fact]
    public Task A_failing_layer_is_reported_by_name_after_the_ones_written() => Headless.Run(async () =>
    {
        var (viewModel, _, files) = await StackAsync();
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("160").ShouldBeTrue();
        viewModel.Editor.Select("Enemy.Spread");
        viewModel.Editor.EditValue("0.5").ShouldBeTrue();
        files.SaveFailure = new System.IO.IOException("The disk is full.");
        files.FailingFile = "hard";

        (await viewModel.SaveAsync(saveAs: false)).ShouldBeFalse();

        viewModel.StatusText.ShouldBe("Could not save: hard.tokens.json: The disk is full.");
        viewModel.Toasts.Items.ShouldContain(t => t.Message == "Saved game.tokens.json");
        viewModel.Editor.Layers.Select(l => l.IsDirty).ShouldBe([false, true]);
    });

    [Fact]
    public Task The_snapshot_script_opens_a_stack() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(Files());

        (await new SnapshotScript { Open = true, AddLayers = 1, Select = "Enemy.Speed" }.RunAsync(viewModel)).ShouldBeTrue();

        viewModel.Editor.Layers.Select(l => l.FileName).ShouldBe(["game.tokens.json", "hard.tokens.json"]);
        viewModel.Editor.Details.ShouldNotBeNull().Layer.ShouldBeSameAs(viewModel.Editor.Layers[1]);
    });

    [Fact]
    public Task A_layer_that_does_not_open_fails_the_snapshot_run() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game).Cancels());

        (await new SnapshotScript { Open = true, AddLayers = 1 }.RunAsync(viewModel)).ShouldBeFalse();
    });
}

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The layout: the tree and problems panes keep their sizes and the problems panel its open state in the settings, the
/// welcome screen lists recent files, and a token file dropped on the window opens.
/// </summary>
public sealed class LayoutTests
{
    private static async Task<(MainViewModel ViewModel, MainWindow Window, EditorSettings Settings)> OpenAsync(EditorSettings? settings = null)
    {
        settings ??= new EditorSettings(new InMemorySettingsStore());
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Broken));
        var window = Ui.ShowWindow(viewModel, Ui.Shell(settings));
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        return (viewModel, window, settings);
    }

    [Fact]
    public Task Dragging_the_tree_splitter_resizes_the_tree_and_remembers_its_width() => Headless.Run(async () =>
    {
        var (_, window, settings) = await OpenAsync();
        var tree = window.Find<Control>("TreePane");
        var before = tree.Bounds.Width;

        window.DragBy(window.Find<GridSplitter>("TreeSplitter"), 80, 0);

        tree.Bounds.Width.ShouldBe(before + 80, 2);
        settings.TreePaneWidth.ShouldNotBeNull().ShouldBe(before + 80, 2);
    });

    [Fact]
    public Task The_saved_tree_width_and_problems_height_are_applied_when_the_view_opens() => Headless.Run(async () =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore()) { TreePaneWidth = 420, ProblemsPaneHeight = 150 };

        var (_, window, _) = await OpenAsync(settings);

        window.Find<Control>("TreePane").Bounds.Width.ShouldBe(420, 1);
        window.Find<Control>("ProblemsPane").Bounds.Height.ShouldBe(150, 1);
    });

    [Fact]
    public Task Dragging_the_problems_splitter_resizes_the_panel_and_remembers_its_height() => Headless.Run(async () =>
    {
        var (_, window, settings) = await OpenAsync();
        var problems = window.Find<Control>("ProblemsPane");
        var before = problems.Bounds.Height;

        window.DragBy(window.Find<GridSplitter>("ProblemsSplitter"), 0, -60);

        problems.Bounds.Height.ShouldBe(before + 60, 2);
        settings.ProblemsPaneHeight.ShouldNotBeNull().ShouldBe(before + 60, 2);
    });

    [Fact]
    public Task Toggling_the_problems_panel_remembers_whether_it_is_open() => Headless.Run(async () =>
    {
        var (viewModel, window, settings) = await OpenAsync();
        viewModel.ProblemsExpanded.ShouldBeTrue();

        window.Click(window.Find<ToggleButton>("ProblemsToggle"));

        viewModel.ProblemsExpanded.ShouldBeFalse();
        settings.ProblemsOpen.ShouldBeFalse();
        window.Find<ListBox>("ProblemList").IsEffectivelyVisible.ShouldBeFalse();

        window.PressKey(Key.J, RawInputModifiers.Control);
        settings.ProblemsOpen.ShouldBeTrue();
    });

    [Fact]
    public Task The_view_stays_usable_at_900_pixels_wide() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Showcase));
        var window = Ui.ShowWindow(viewModel, Ui.Shell(), width: 900, height: 600);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("elevation.card");
        Ui.Settle();

        window.Find<Control>("Inspector").Bounds.Width.ShouldBeGreaterThan(420);
        window.Find<Control>("TreePane").Bounds.Width.ShouldBeGreaterThan(220);
        window.Find<Button>("SaveButton").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<Button>("ThemeButton").IsEffectivelyVisible.ShouldBeTrue();
    });

    [Fact]
    public Task The_welcome_screen_lists_recent_files_and_opens_the_one_clicked() => Headless.Run(() =>
    {
        var opened = new List<string>();
        var settings = new EditorSettings(new InMemorySettingsStore());
        settings.RecentFiles.Add(System.IO.Path.Combine("C:", "tokens", "game.tokens.json"));
        var shell = Ui.Shell(settings, path =>
        {
            opened.Add(path);
            return Task.FromResult(true);
        });

        var window = Ui.ShowWindow(new MainViewModel(new FakeFileAccess()), shell);

        var recent = window.Find<RecentFilesList>("RecentFiles");
        recent.IsEffectivelyVisible.ShouldBeTrue();
        recent.Files.Count.ShouldBe(1);
        window.Click(EditorHostParts.Find<Button>(recent, "OpenRecentButton"));
        opened.ShouldBe([System.IO.Path.Combine("C:", "tokens", "game.tokens.json")]);
    });

    [Fact]
    public Task A_token_file_dropped_on_the_window_opens_through_the_shell() => Headless.Run(async () =>
    {
        // Avalonia's storage items cannot be made outside Avalonia (nor by the headless platform), so the drop is driven
        // from the path the drop handler reads off the dropped file.
        var opened = new List<string>();
        var shell = Ui.Shell(openRecent: path =>
        {
            opened.Add(path);
            return Task.FromResult(true);
        });
        var window = Ui.ShowWindow(new MainViewModel(new FakeFileAccess()), shell);
        var view = window.Find<ListBox>("TokenTree").FindLogicalAncestorOfType<MainView>().ShouldNotBeNull();
        var path = System.IO.Path.Combine("C:", "tokens", "dropped.tokens.json");

        await view.OpenDroppedAsync(path, item: null);

        opened.ShouldBe([path]);
    });

    [Fact]
    public Task Dragging_text_over_the_window_shows_no_drop_target() => Headless.Run(() =>
    {
        var window = Ui.ShowWindow(new MainViewModel(new FakeFileAccess()), Ui.Shell());
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText("not a file"));
        var middle = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);

        window.DragDrop(middle, RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);

        window.Find<Control>("DropOverlay").IsVisible.ShouldBeFalse();
        window.DragDrop(middle, RawDragEventType.DragLeave, data, DragDropEffects.Copy, RawInputModifiers.None);
    });

    [Fact]
    public Task Saved_pane_sizes_too_big_for_the_window_are_clamped_so_the_inspector_stays_visible() => Headless.Run(async () =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore()) { TreePaneWidth = 5000, ProblemsPaneHeight = 5000 };

        var (_, window, _) = await OpenAsync(settings);

        window.Find<Control>("Inspector").Bounds.Width.ShouldBeGreaterThanOrEqualTo(420);
        window.Find<Control>("Panes").Bounds.Height.ShouldBeGreaterThan(150);
    });

    [Fact]
    public Task The_color_channel_scale_comes_from_the_settings_and_a_change_is_saved() => Headless.Run(async () =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore()) { ColorChannelsAsBytes = false };
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel, Ui.Shell(settings));
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("color.accent");
        Ui.Settle();
        AmberIndex.Editor.ValueEditors.ColorEditor.ByteChannels.ShouldBeFalse();

        window.Click(window.Find<ContentControl>("ValueEditorHost").GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ChannelScaleButton"));

        settings.ColorChannelsAsBytes.ShouldBeTrue();
    });
}

/// <summary>Finds a named part inside a control.</summary>
internal static class EditorHostParts
{
    public static T Find<T>(Visual root, string name)
        where T : Control =>
        System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<T>(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root)), c => c.Name == name);
}

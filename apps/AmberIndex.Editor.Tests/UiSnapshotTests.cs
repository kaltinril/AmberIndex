using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The editor's main states drawn in both themes: the welcome screen, the inspector for a color, a shadow, an alias and a
/// group, the filtered tree, the add dialog, the context menu and the command palette. Each frame is checked in memory;
/// with <c>AMBERINDEX_UI_SNAPSHOTS</c> set to a folder the frames are also written there as <c>ui2-*.png</c> to look at.
/// </summary>
public sealed class UiSnapshotTests
{
    private static async Task<(MainViewModel ViewModel, MainWindow Window)> OpenAsync(string theme, double width = 1280, double height = 800)
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("showcase.tokens.json", Fixtures.Showcase));
        var window = new MainWindow { DataContext = viewModel, Width = width, Height = height, RequestedThemeVariant = Theme(theme) };
        EditorShell.SetShell(window, Ui.Shell());
        window.Show();
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        return (viewModel, window);
    }

    private static ThemeVariant Theme(string theme) => theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_welcome_screen_with_recent_files(string theme) => Headless.Run(() =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore());
        settings.RecentFiles.Add(Path.Combine("C:", "games", "ShadowDusk", "Content", "tuning.tokens.json"));
        settings.RecentFiles.Add(Path.Combine("C:", "games", "KernSmith", "ui.tokens.json"));
        settings.RecentFiles.Add(Path.Combine("C:", "work", "brand", "colors.tokens.json"));
        var window = new MainWindow { DataContext = new MainViewModel(new FakeFileAccess()), Width = 1280, Height = 800, RequestedThemeVariant = Theme(theme) };
        EditorShell.SetShell(window, Ui.Shell(settings, _ => Task.FromResult(true)));
        window.Show();
        Ui.Settle();

        using var frame = Capture(window, "ui2-welcome-" + theme);
        Ui.DistinctColors(frame, 360, 120, 560, 520).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light", "brand.amber", "color")]
    [InlineData("dark", "brand.amber", "color")]
    [InlineData("light", "elevation.card", "shadow")]
    [InlineData("dark", "elevation.card", "shadow")]
    [InlineData("light", "brand.highlight", "alias")]
    [InlineData("dark", "brand.highlight", "alias")]
    [InlineData("light", "brand", "group")]
    [InlineData("dark", "Enemy.Broken", "error")]
    [InlineData("light", "flags.debug", "raw")]
    public Task The_inspector(string theme, string path, string name) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(theme);
        viewModel.Editor.Select(path).ShouldBeTrue();
        Ui.Settle();

        using var frame = Capture(window, "ui2-" + name + "-" + theme);
        Ui.DistinctColors(frame, 320, 60, 900, 500).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_filtered_tree(string theme) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(theme);
        viewModel.Editor.FilterText = "s";
        viewModel.Editor.FilterType = "dimension";
        viewModel.Editor.Select("space.medium");
        Ui.Settle();

        using var frame = Capture(window, "ui2-filter-" + theme);
        Ui.DistinctColors(frame, 0, 60, 300, 300).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_add_dialog(string theme) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(theme);
        viewModel.Editor.Select("brand");
        viewModel.OpenAdd(group: false, parentPath: null);
        viewModel.AddName = "warning";
        Ui.Settle();

        using var frame = Capture(window, "ui2-add-" + theme);
        Ui.DistinctColors(frame, 390, 70, 500, 500).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_command_palette(string theme) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(theme);
        viewModel.Editor.Select("brand.amber");
        Ui.Settle();
        var view = window.GetVisualDescendants().OfType<MainView>().Single();

        window.Find<CommandPalette>("Palette").ShowCommands(view.Commands.ShouldNotBeNull());
        Ui.Settle();

        using var frame = Capture(window, "ui2-palette-" + theme);
        Ui.DistinctColors(frame, 340, 80, 600, 400).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_context_menu(string theme) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(theme);
        viewModel.Editor.Select("brand.sky");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");
        var row = tree.ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull();
        var menu = tree.ContextMenu.ShouldNotBeNull();

        row.Focus();
        menu.Open(tree);
        Ui.Settle();

        var popup = TopLevel.GetTopLevel(menu).ShouldNotBeNull();
        using var frame = Capture(popup, "ui2-contextmenu-" + theme);
        frame.PixelSize.Width.ShouldBeGreaterThan(100);
        menu.Close();
    });

    // A two-layer stack: the layers list above the tree, the layer chip, the inspector's layer section with the value it
    // overrides, and a problem naming its file.
    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task A_stack_of_two_layers(string theme) => Headless.Run(async () =>
    {
        const string Hard = """
            {
              "brand": { "amber": { "$value": { "colorSpace": "srgb", "components": [0.851, 0.373, 0.008], "hex": "#d95f02" } } },
              "Enemy": { "Speed": { "$value": 180 }, "Rage": { "$value": "{Enemy.Fury}" } }
            }
            """;
        var files = new FakeFileAccess().Returns("showcase.tokens.json", Fixtures.Showcase).Returns("hard.tokens.json", Hard);
        var viewModel = new MainViewModel(files);
        var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 800, RequestedThemeVariant = Theme(theme) };
        EditorShell.SetShell(window, Ui.Shell());
        window.Show();
        await viewModel.OpenAsync();
        await viewModel.AddLayerAsync();
        viewModel.Editor.Select("brand.amber").ShouldBeTrue();
        viewModel.Editor.Select("Enemy.Speed").ShouldBeTrue();
        viewModel.Editor.EditValue("200").ShouldBeTrue();
        Ui.Settle();

        using var frame = Capture(window, "ui2-layers-" + theme);
        Ui.DistinctColors(frame, 0, 60, 300, 200).ShouldBeGreaterThan(20);
    });

    // A rename in a two-layer stack that rewrites an alias in one file and an alias and a $ref pointer in the other: the
    // card lists each before anything changes.
    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_rename_preview(string theme) => Headless.Run(async () =>
    {
        const string Hard = """
            {
              "Enemy": { "Dash": { "$value": "{Enemy.Speed}" }, "Charge": { "$value": { "$ref": "#/Enemy/Speed/$value" } } }
            }
            """;
        var files = new FakeFileAccess().Returns("showcase.tokens.json", Fixtures.Showcase).Returns("hard.tokens.json", Hard);
        var viewModel = new MainViewModel(files);
        var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 800, RequestedThemeVariant = Theme(theme) };
        EditorShell.SetShell(window, Ui.Shell());
        window.Show();
        await viewModel.OpenAsync();
        await viewModel.AddLayerAsync();
        viewModel.Editor.Select("Enemy.Speed").ShouldBeTrue();
        Ui.Settle();

        _ = viewModel.RenameAsync("Pace");
        Ui.Settle();

        viewModel.PromptRewrites.Count.ShouldBe(3);
        using var frame = Capture(window, "ui2-rename-preview-" + theme);
        Ui.DistinctColors(frame, 340, 200, 600, 400).ShouldBeGreaterThan(20);
    });

    // The file changed on disk while the editor has unsaved changes to it: the card asks whether to reload or keep them.
    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_external_change_question(string theme) => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync(theme);
        viewModel.Editor.Select("Enemy.Speed").ShouldBeTrue();
        viewModel.Editor.EditValue("130").ShouldBeTrue();
        Ui.Settle();

        _ = viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], System.Text.Encoding.UTF8.GetBytes(Fixtures.Showcase.Replace("120", "150")));
        Ui.Settle();

        viewModel.IsPromptOpen.ShouldBeTrue();
        using var frame = Capture(window, "ui2-external-change-" + theme);
        Ui.DistinctColors(frame, 400, 250, 480, 300).ShouldBeGreaterThan(20);
    });

    [Fact]
    public Task The_narrowest_window() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync("light", width: 900, height: 600);
        viewModel.Editor.Select("elevation.card");
        Ui.Settle();

        using var frame = Capture(window, "ui2-narrow-light");
        frame.PixelSize.Width.ShouldBe(900);
    });

    private static WriteableBitmap Capture(TopLevel window, string name)
    {
        Ui.Settle();
        var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        if (Environment.GetEnvironmentVariable("AMBERINDEX_UI_SNAPSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
        }

        Baselines.Check(frame, name);
        return frame;
    }
}

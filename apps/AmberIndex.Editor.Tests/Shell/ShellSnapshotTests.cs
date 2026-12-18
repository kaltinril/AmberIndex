using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>
/// The palette, a toast stack and the recent files list drawn in both themes. Each frame is checked in memory; with
/// <c>AMBERINDEX_SHELL_SNAPSHOTS</c> set to a folder the frames are also written there as <c>shell-*.png</c> to look at.
/// </summary>
public sealed class ShellSnapshotTests
{
    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_command_palette_draws_its_card_rows_and_key_caps(string theme) => Headless.Run(() =>
    {
        var palette = new CommandPalette();
        var window = Show(theme, 960, 600, new Panel { Children = { Backdrop(), palette } });
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        registry.Add(StandardCommand.Save, () => { });
        registry.Add(StandardCommand.SaveAs, () => { });
        registry.Add(StandardCommand.Open, () => { });
        registry.Add(StandardCommand.CommandPalette, () => { });
        registry.Add(StandardCommand.ToggleProblems, () => { });
        registry.Add(StandardCommand.CopyPath, () => { }, () => false);
        registry.Add(StandardCommand.GoToToken, () => { });

        palette.ShowCommands(registry);
        Ui.Settle();
        window.KeyTextInput("sa");
        Ui.Settle();

        using var frame = Capture(window, "shell-palette-" + theme);
        Ui.DistinctColors(frame, 180, 80, 600, 260).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task Go_to_token_draws_paths_in_the_monospace_face_with_their_types(string theme) => Headless.Run(() =>
    {
        var palette = new CommandPalette();
        var window = Show(theme, 960, 600, new Panel { Children = { Backdrop(), palette } });
        PaletteItem[] tokens =
        [
            new("Enemy.Speed", "number") { IconKey = "Icon.Token", IsCode = true },
            new("Enemy.Spread", "number") { IconKey = "Icon.Token", IsCode = true },
            new("Enemy.Run", "number") { IconKey = "Icon.Alias", IsCode = true },
            new("color.accent", "color") { IconKey = "Icon.Token", IsCode = true },
            new("Water.Submersion", "number") { IconKey = "Icon.Token", IsCode = true },
        ];

        palette.ShowItems(tokens, "Go to a token by its path", _ => { });
        Ui.Settle();
        window.KeyTextInput("es");
        Ui.Settle();

        using var frame = Capture(window, "shell-goto-" + theme);
        Ui.DistinctColors(frame, 180, 80, 600, 200).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task A_toast_stack_draws_each_kind(string theme) => Headless.Run(() =>
    {
        var host = new ToastHost { Queue = new ToastQueue(new ManualScheduler()) };
        var window = Show(theme, 960, 600, new Panel { Children = { Backdrop(), host } });

        host.Show(ToastKind.Info, "Copied Enemy.Speed to the clipboard");
        host.Show(ToastKind.Success, "Saved game.tokens.json");
        host.Show(ToastKind.Warning, "Reloaded with 2 problems: an alias points at a token that does not exist", "Show");
        host.Show(ToastKind.Error, "Deleted Enemy.Spread", "Undo", () => { });
        Ui.Settle();

        using var frame = Capture(window, "shell-toasts-" + theme);
        Ui.DistinctColors(frame, 560, 250, 380, 330).ShouldBeGreaterThan(20);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_recent_files_list_draws_names_and_folders(string theme) => Headless.Run(() =>
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);
        recent.Add(@"C:\Users\dev\Projects\ShadowDusk\Content\ui.tokens.json");
        recent.Add(@"D:\Games\KernSmith\fonts.tokens.json");
        recent.Add(@"C:\Users\dev\Projects\ShadowDusk\Content\Tuning\enemies-and-bosses-with-a-long-name.tokens.json");
        recent.Add(@"C:\FRB2\AnimationEditor\game.tokens.json");
        var list = new RecentFilesList();
        list.Bind(recent, _ => true);
        var card = new Border { Classes = { "card" }, Width = 520, Padding = new Thickness(16, 18, 16, 14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = list };
        var window = Show(theme, 760, 420, card);
        var second = list.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "OpenRecentButton").ElementAt(1);
        window.MouseMove(second.TranslatePoint(new Point(40, 10), window).ShouldNotBeNull());

        using var frame = Capture(window, "shell-recent-" + theme);
        Ui.DistinctColors(frame, 140, 80, 480, 260).ShouldBeGreaterThan(20);
    });

    private static Window Show(string theme, double width, double height, Control content)
    {
        var window = new Window
        {
            Width = width,
            Height = height,
            Content = content,
            RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
        };
        window[!Window.BackgroundProperty] = window.GetResourceObservable("Amber.WindowBackground").ToBinding();
        window.Show();
        Ui.Settle();
        return window;
    }

    // Something under the overlay, so the snapshot shows how the scrim and the card sit over the editor.
    private static Control Backdrop() => new Border
    {
        Classes = { "card" },
        Margin = new Thickness(16),
        Child = new TextBlock { Text = "TOKENS", Classes = { "title" }, Margin = new Thickness(16, 14) },
    };

    private static WriteableBitmap Capture(Window window, string name)
    {
        Ui.Settle();
        var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        if (Environment.GetEnvironmentVariable("AMBERINDEX_SHELL_SNAPSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
        }

        Baselines.Check(frame, name);
        return frame;
    }
}

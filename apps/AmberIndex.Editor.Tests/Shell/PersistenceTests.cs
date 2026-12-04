using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The theme and the window placement are restored from the settings and saved back.</summary>
public sealed class PersistenceTests
{
    [Fact]
    public Task The_saved_theme_is_applied_and_a_new_choice_is_saved() => Headless.Run(() =>
    {
        var file = new InMemorySettingsFile();
        var settings = new EditorSettings(new JsonSettingsStore(file)) { Theme = EditorTheme.Dark };
        var window = new Window();

        ThemePersistence.Attach(window, settings);
        window.RequestedThemeVariant.ShouldBe(ThemeVariant.Dark);

        window.RequestedThemeVariant = ThemeVariant.Light;

        settings.Theme.ShouldBe(EditorTheme.Light);
        new EditorSettings(new JsonSettingsStore(file)).Theme.ShouldBe(EditorTheme.Light);
    });

    [Fact]
    public Task A_window_opens_where_it_was_closed_and_saves_where_it_is_on_close() => Headless.Run(() =>
    {
        var file = new InMemorySettingsFile();
        var settings = new EditorSettings(new JsonSettingsStore(file)) { Window = new WindowPlacement(40, 30, 1100, 700, IsMaximized: false) };
        var window = new Window { Width = 1280, Height = 800, MinWidth = 900, MinHeight = 560 };

        WindowPlacementTracker.Attach(window, settings);
        window.Show();
        Ui.Settle();

        window.Width.ShouldBe(1100);
        window.Height.ShouldBe(700);
        window.WindowStartupLocation.ShouldBe(WindowStartupLocation.Manual);

        window.Width = 1000;
        window.Height = 650;
        Ui.Settle();
        window.Close();

        var saved = new EditorSettings(new JsonSettingsStore(file)).Window.ShouldNotBeNull();
        saved.Width.ShouldBe(1000);
        saved.Height.ShouldBe(650);
        saved.IsMaximized.ShouldBeFalse();
    });

    [Fact]
    public Task A_maximized_window_is_restored_maximized() => Headless.Run(() =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore()) { Window = new WindowPlacement(40, 30, 1100, 700, IsMaximized: true) };
        var window = new Window { MinWidth = 900, MinHeight = 560 };

        WindowPlacementTracker.Attach(window, settings);

        window.WindowState.ShouldBe(WindowState.Maximized);
        window.Width.ShouldBe(1100);
    });

    [Fact]
    public Task Without_a_saved_placement_the_window_keeps_its_own() => Headless.Run(() =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore());
        var window = new Window { Width = 1280, Height = 800, WindowStartupLocation = WindowStartupLocation.CenterScreen };

        WindowPlacementTracker.Attach(window, settings);

        window.Width.ShouldBe(1280);
        window.WindowStartupLocation.ShouldBe(WindowStartupLocation.CenterScreen);
    });

    [Fact]
    public Task A_shell_set_on_the_window_reaches_every_control_inside_it() => Headless.Run(async () =>
    {
        var settings = new EditorSettings(new InMemorySettingsStore());
        var opened = new System.Collections.Generic.List<string>();
        var shell = new EditorShell(settings, ShortcutPlatform.MacOS, path =>
        {
            opened.Add(path);
            return Task.FromResult(true);
        }, _ => true);
        var inner = new Button();
        var window = new Window { Content = new Border { Child = inner } };

        EditorShell.SetShell(window, shell);
        window.Show();
        Ui.Settle();

        EditorShell.GetShell(inner).ShouldBeSameAs(shell);
        shell.HasRecentFiles.ShouldBeTrue();
        shell.CreateRegistry().Platform.ShouldBe(ShortcutPlatform.MacOS);
        (await shell.OpenRecentAsync("/a.tokens.json")).ShouldBeTrue();
        opened.ShouldBe(["/a.tokens.json"]);

        var browser = new EditorShell(settings, ShortcutPlatform.Windows);
        browser.HasRecentFiles.ShouldBeFalse();
        browser.FileExists("/a.tokens.json").ShouldBeFalse();
        (await browser.OpenRecentAsync("/a.tokens.json")).ShouldBeFalse();
    });

    [Fact]
    public async Task A_path_queued_for_the_next_open_is_used_once_and_forgotten_when_the_open_never_asks()
    {
        var pending = new PendingOpenPath();
        string? seen = null;

        (await pending.OpenAsync("/a.tokens.json", () =>
        {
            seen = pending.Take();
            return Task.FromResult(true);
        })).ShouldBeTrue();
        seen.ShouldBe("/a.tokens.json");
        pending.Take().ShouldBeNull();

        // The user kept their unsaved changes: the open never asked for a path, and the next open must not get this one.
        (await pending.OpenAsync("/b.tokens.json", () => Task.FromResult(false))).ShouldBeFalse();
        pending.Take().ShouldBeNull();
    }
}

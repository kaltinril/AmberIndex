using AmberIndex.Editor.Shell;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The editor's settings: typed values over a string store, and the JSON settings file.</summary>
public sealed class SettingsTests
{
    [Fact]
    public void Fresh_settings_hold_the_defaults()
    {
        var settings = new EditorSettings(new InMemorySettingsStore());

        settings.Theme.ShouldBe(EditorTheme.System);
        settings.Window.ShouldBeNull();
        settings.TreePaneWidth.ShouldBeNull();
        settings.ProblemsPaneHeight.ShouldBeNull();
        settings.ProblemsOpen.ShouldBeTrue();
        settings.ColorChannelsAsBytes.ShouldBeTrue();
        settings.LastDirectory.ShouldBeNull();
        settings.RecentFiles.Paths.ShouldBeEmpty();
    }

    [Fact]
    public void Every_setting_survives_a_save_and_a_reload_of_the_settings_file()
    {
        var file = new InMemorySettingsFile();
        var settings = new EditorSettings(new JsonSettingsStore(file));
        settings.Theme = EditorTheme.Dark;
        settings.Window = new WindowPlacement(-1200, 40, 1024.5, 700, IsMaximized: true);
        settings.TreePaneWidth = 412;
        settings.ProblemsPaneHeight = 180.25;
        settings.ProblemsOpen = false;
        settings.ColorChannelsAsBytes = false;
        settings.LastDirectory = "C:/games/tokens";
        settings.RecentFiles.Add("C:/games/a.tokens.json");
        settings.RecentFiles.Add("C:/games/\"quoted\" \u00e9.tokens.json");
        settings.Save();

        var reloaded = new EditorSettings(new JsonSettingsStore(file));

        reloaded.Theme.ShouldBe(EditorTheme.Dark);
        reloaded.Window.ShouldBe(new WindowPlacement(-1200, 40, 1024.5, 700, IsMaximized: true));
        reloaded.TreePaneWidth.ShouldBe(412);
        reloaded.ProblemsPaneHeight.ShouldBe(180.25);
        reloaded.ProblemsOpen.ShouldBeFalse();
        reloaded.ColorChannelsAsBytes.ShouldBeFalse();
        reloaded.LastDirectory.ShouldBe("C:/games/tokens");
        reloaded.RecentFiles.Paths.ShouldBe(["C:/games/\"quoted\" \u00e9.tokens.json", "C:/games/a.tokens.json"]);
    }

    [Fact]
    public void The_settings_file_is_written_only_when_something_changed()
    {
        var file = new InMemorySettingsFile();
        var settings = new EditorSettings(new JsonSettingsStore(file));

        settings.Save();
        file.Writes.ShouldBe(0);

        settings.ProblemsOpen = false;
        settings.Save();
        settings.Save();
        file.Writes.ShouldBe(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{\"theme\": \"dark\"")]
    [InlineData("{\"theme\": 42, \"window.width\": \"wide\", \"problems.open\": \"maybe\"}")]
    [InlineData("\"just a string\"")]
    public void A_damaged_settings_file_falls_back_to_the_defaults_without_throwing(string content)
    {
        var settings = new EditorSettings(new JsonSettingsStore(new InMemorySettingsFile { Content = content }));

        settings.Theme.ShouldBe(EditorTheme.System);
        settings.Window.ShouldBeNull();
        settings.ProblemsOpen.ShouldBeTrue();
        settings.RecentFiles.Paths.ShouldBeEmpty();
    }

    [Fact]
    public void A_settings_file_that_cannot_be_read_falls_back_to_the_defaults()
    {
        var settings = new EditorSettings(new JsonSettingsStore(new InMemorySettingsFile { ReadFailure = new System.IO.IOException("locked") }));

        settings.Theme.ShouldBe(EditorTheme.System);
    }

    [Fact]
    public void A_settings_file_that_cannot_be_written_is_not_an_error()
    {
        var file = new InMemorySettingsFile { WriteFailure = new System.UnauthorizedAccessException("read-only") };
        var settings = new EditorSettings(new JsonSettingsStore(file));
        settings.Theme = EditorTheme.Light;

        Should.NotThrow(settings.Save);
        settings.Theme.ShouldBe(EditorTheme.Light);
    }

    [Fact]
    public void A_lenient_settings_file_with_comments_and_trailing_commas_still_loads()
    {
        var file = new InMemorySettingsFile { Content = "{\n  // edited by hand\n  \"theme\": \"light\",\n}\n" };

        new EditorSettings(new JsonSettingsStore(file)).Theme.ShouldBe(EditorTheme.Light);
    }

    [Fact]
    public void Unknown_keys_in_the_settings_file_are_kept()
    {
        var file = new InMemorySettingsFile { Content = "{\"future.setting\": \"on\"}" };
        var settings = new EditorSettings(new JsonSettingsStore(file));
        settings.ProblemsOpen = false;
        settings.Save();

        new JsonSettingsStore(file).Get("future.setting").ShouldBe("on");
    }

    [Fact]
    public void Window_sizes_that_are_not_finite_or_positive_are_ignored()
    {
        var store = new InMemorySettingsStore();
        store.Set("window.x", "10");
        store.Set("window.y", "10");
        store.Set("window.width", "NaN");
        store.Set("window.height", "600");

        new EditorSettings(store).Window.ShouldBeNull();

        store.Set("window.width", "-5");
        new EditorSettings(store).Window.ShouldBeNull();
    }

    [Fact]
    public void Typed_values_are_written_in_the_invariant_culture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            var store = new InMemorySettingsStore();
            store.SetDouble("width", 12.5);
            store.Get("width").ShouldBe("12.5");
            store.GetDouble("width").ShouldBe(12.5);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Clearing_a_setting_removes_it()
    {
        var settings = new EditorSettings(new InMemorySettingsStore()) { LastDirectory = "C:/x", TreePaneWidth = 300 };

        settings.LastDirectory = null;
        settings.TreePaneWidth = null;

        settings.LastDirectory.ShouldBeNull();
        settings.TreePaneWidth.ShouldBeNull();
        settings.Store.Get("lastDirectory").ShouldBeNull();
    }

    [Fact]
    public void Themes_map_to_avalonia_theme_variants_both_ways()
    {
        EditorSettings.ToThemeVariant(EditorTheme.Dark).ShouldBe(Avalonia.Styling.ThemeVariant.Dark);
        EditorSettings.ToThemeVariant(EditorTheme.Light).ShouldBe(Avalonia.Styling.ThemeVariant.Light);
        EditorSettings.ToThemeVariant(EditorTheme.System).ShouldBe(Avalonia.Styling.ThemeVariant.Default);
        EditorSettings.FromThemeVariant(Avalonia.Styling.ThemeVariant.Dark).ShouldBe(EditorTheme.Dark);
        EditorSettings.FromThemeVariant(null).ShouldBe(EditorTheme.System);
    }
}

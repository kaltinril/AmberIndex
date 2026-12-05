using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The command palette: fuzzy search over the commands or the integrator's items, driven from the keyboard.</summary>
public sealed class CommandPaletteTests
{
    [Fact]
    public void The_model_ranks_the_closest_titles_first_and_runnable_items_before_disabled_ones()
    {
        var model = new PaletteModel(
        [
            new PaletteItem("Toggle problems panel", "View"),
            new PaletteItem("Save", "File") { IsEnabled = false },
            new PaletteItem("Save as...", "File"),
            new PaletteItem("Close file", "File"),
        ]);

        model.Results.Select(r => r.Title).ShouldBe(["Toggle problems panel", "Save as...", "Close file", "Save"]);

        model.Query = "sa";

        model.Results.Select(r => r.Title).ShouldBe(["Save as...", "Toggle problems panel", "Save"]);
        model.SelectedIndex.ShouldBe(0);
        model.Results[0].Highlights.ShouldBe([0, 1]);
    }

    [Fact]
    public void The_model_also_matches_the_category_before_the_title()
    {
        var model = new PaletteModel([new PaletteItem("Save", "File"), new PaletteItem("Undo", "Edit")]) { Query = "file save" };

        model.Results.Select(r => r.Title).ShouldBe(["Save"]);
        model.Results[0].Highlights.ShouldBe([0, 1, 2, 3]);
    }

    [Fact]
    public void The_model_moves_the_selection_with_wrap_around_and_chooses_only_runnable_items()
    {
        var model = new PaletteModel(
        [
            new PaletteItem("One", string.Empty),
            new PaletteItem("Two", string.Empty),
            new PaletteItem("Three", string.Empty) { IsEnabled = false },
        ]);

        model.MoveSelection(1);
        model.Selected!.Title.ShouldBe("Two");
        model.MoveSelection(1);
        model.Selected!.Title.ShouldBe("Three");
        model.Choose().ShouldBeNull();
        model.MoveSelection(1);
        model.Selected!.Title.ShouldBe("One");
        model.MoveSelection(-1);
        model.Selected!.Title.ShouldBe("Three");
        model.MoveSelection(-1);
        model.Choose()!.Title.ShouldBe("Two");

        model.Query = "zzz";
        model.Results.ShouldBeEmpty();
        model.Selected.ShouldBeNull();
        model.MoveSelection(1);
        model.Choose().ShouldBeNull();
    }

    [Fact]
    public Task Typing_filters_the_commands_and_enter_runs_the_selected_one() => Headless.Run(() =>
    {
        var (window, palette) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var ran = new List<string>();
        registry.Add(StandardCommand.Save, () => ran.Add("save"));
        registry.Add(StandardCommand.SaveAs, () => ran.Add("saveAs"));
        registry.Add(StandardCommand.ToggleProblems, () => ran.Add("problems"));
        registry.Add(StandardCommand.Dismiss, () => ran.Add("dismiss"));

        palette.ShowCommands(registry);
        Ui.Settle();

        palette.IsOpen.ShouldBeTrue();
        var search = palette.FindControl<TextBox>("SearchBox").ShouldNotBeNull();
        search.IsFocused.ShouldBeTrue();
        palette.Model!.Results.Select(r => r.Title).ShouldBe(["Save", "Save as...", "Toggle problems panel"]);
        palette.Model.Results[0].GestureParts.ShouldBe(["Ctrl", "S"]);

        window.KeyTextInput("sav");
        Ui.Settle();
        palette.Model.Query.ShouldBe("sav");
        palette.Model.Results.Select(r => r.Title).ShouldBe(["Save", "Save as..."]);
        var results = palette.FindControl<ListBox>("Results").ShouldNotBeNull();
        results.SelectedIndex.ShouldBe(0);
        results.ContainerFromIndex(0).ShouldBeOfType<ListBoxItem>().IsSelected.ShouldBeTrue();

        Press(window, Key.Down);
        results.SelectedIndex.ShouldBe(1);
        palette.Model.SelectedIndex.ShouldBe(1);
        Press(window, Key.Enter);

        ran.ShouldBe(["saveAs"]);
        palette.IsOpen.ShouldBeFalse();
    });

    [Fact]
    public Task Escape_closes_the_palette_without_running_anything_and_gives_the_keyboard_back() => Headless.Run(() =>
    {
        var (window, palette) = ShowWindow();
        var button = ((Panel)window.Content!).Children.OfType<Button>().Single();
        button.Focus();
        Ui.Settle();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var ran = 0;
        registry.Add(StandardCommand.Save, () => ran++);
        var closed = 0;
        palette.Closed += (_, _) => closed++;

        palette.ShowCommands(registry);
        Ui.Settle();
        Press(window, Key.Escape);

        palette.IsOpen.ShouldBeFalse();
        ran.ShouldBe(0);
        closed.ShouldBe(1);
        button.IsFocused.ShouldBeTrue();
    });

    [Fact]
    public Task Disabled_commands_are_shown_dimmed_and_enter_does_not_run_them() => Headless.Run(() =>
    {
        var (window, palette) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var ran = 0;
        registry.Add(StandardCommand.Save, () => ran++, () => false);

        palette.ShowCommands(registry);
        Ui.Settle();

        var row = palette.FindControl<ListBox>("Results").ShouldNotBeNull().ContainerFromIndex(0).ShouldNotBeNull();
        row.Classes.ShouldContain("disabled");
        Press(window, Key.Enter);

        ran.ShouldBe(0);
        palette.IsOpen.ShouldBeTrue();
    });

    [Fact]
    public Task Clicking_a_row_runs_it() => Headless.Run(() =>
    {
        var (window, palette) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var ran = new List<string>();
        registry.Add(StandardCommand.Save, () => ran.Add("save"));
        registry.Add(StandardCommand.Open, () => ran.Add("open"));

        palette.ShowCommands(registry);
        Ui.Settle();
        var row = palette.FindControl<ListBox>("Results").ShouldNotBeNull().ContainerFromIndex(1).ShouldNotBeNull();
        window.Click(row);

        ran.ShouldBe(["open"]);
        palette.IsOpen.ShouldBeFalse();
    });

    [Fact]
    public Task Go_to_token_lists_the_integrator_s_items_and_returns_the_chosen_one() => Headless.Run(() =>
    {
        var (window, palette) = ShowWindow();
        PaletteItem? chosen = null;
        PaletteItem[] tokens =
        [
            new("Enemy.Speed", "number") { IconKey = "Icon.Token", Tag = "Enemy.Speed" },
            new("Enemy.Spread", "number") { IconKey = "Icon.Token" },
            new("color.accent", "color") { IconKey = "Icon.Token" },
        ];

        palette.ShowItems(tokens, "Go to a token by its path", item => chosen = item);
        Ui.Settle();

        palette.FindControl<TextBox>("SearchBox").ShouldNotBeNull().PlaceholderText.ShouldBe("Go to a token by its path");
        window.KeyTextInput("es");
        Ui.Settle();
        palette.Model!.Results[0].Title.ShouldBe("Enemy.Speed");
        Press(window, Key.Enter);

        chosen.ShouldBeSameAs(tokens[0]);
        chosen!.Tag.ShouldBe("Enemy.Speed");
    });

    [Fact]
    public Task Matched_letters_are_highlighted_in_the_rows() => Headless.Run(() =>
    {
        var (window, palette) = ShowWindow();
        palette.ShowItems([new PaletteItem("Enemy.Speed", "number")], "Go to token", _ => { });
        Ui.Settle();
        window.KeyTextInput("es");
        Ui.Settle();

        var text = palette.FindControl<ListBox>("Results").ShouldNotBeNull().ContainerFromIndex(0).ShouldNotBeNull()
            .FindDescendant<HighlightedText>().ShouldNotBeNull();
        text.Inlines.ShouldNotBeNull().Count.ShouldBe(4);
    });

    private static (Window Window, CommandPalette Palette) ShowWindow()
    {
        var palette = new CommandPalette();
        var window = new Window
        {
            Width = 900,
            Height = 600,
            Content = new Panel { Children = { new Button { Name = "Before", Content = "Before" }, palette } },
        };
        window.Show();
        Ui.Settle();
        return (window, palette);
    }

    private static void Press(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Ui.Settle();
    }
}

internal static class VisualSearch
{
    public static T? FindDescendant<T>(this Avalonia.Visual visual)
        where T : Avalonia.Visual =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(visual).OfType<T>().FirstOrDefault();
}

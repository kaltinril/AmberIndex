using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The welcome screen's recent files: name and folder, click to open, remove from the list.</summary>
public sealed class RecentFilesListTests
{
    [Fact]
    public Task The_list_shows_each_existing_file_s_name_and_folder_most_recent_first() => Headless.Run(() =>
    {
        var (_, list, _) = ShowWindow(["/games/a.tokens.json", "/games/gone.tokens.json", "/ui/b.tokens.json"], exists: p => !p.Contains("gone", StringComparison.Ordinal));

        list.IsVisible.ShouldBeTrue();
        list.Files.Select(f => f.Path).ShouldBe(["/ui/b.tokens.json", "/games/a.tokens.json"]);
        var texts = list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        texts.ShouldContain("b.tokens.json");
        texts.ShouldContain(System.IO.Path.GetDirectoryName("/ui/b.tokens.json"));
    });

    [Fact]
    public Task Clicking_a_file_asks_to_open_it() => Headless.Run(() =>
    {
        var (window, list, _) = ShowWindow(["/games/a.tokens.json", "/ui/b.tokens.json"]);
        var opened = new List<string>();
        list.OpenRequested += (_, e) => opened.Add(e.Path);

        window.Click(Rows(list)[1]);

        opened.ShouldBe(["/games/a.tokens.json"]);
    });

    [Fact]
    public Task The_remove_button_takes_a_file_off_the_list() => Headless.Run(() =>
    {
        var (window, list, recent) = ShowWindow(["/games/a.tokens.json", "/ui/b.tokens.json"]);
        var opened = 0;
        list.OpenRequested += (_, _) => opened++;

        var remove = list.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RemoveRecentButton").First();
        remove.Command!.Execute(remove.CommandParameter);
        Ui.Settle();

        recent.Paths.ShouldBe(["/games/a.tokens.json"]);
        list.Files.Select(f => f.Path).ShouldBe(["/games/a.tokens.json"]);
        Rows(list).Count.ShouldBe(1);
        opened.ShouldBe(0);
    });

    [Fact]
    public Task Delete_on_a_focused_file_removes_it_and_an_empty_list_hides() => Headless.Run(() =>
    {
        var (window, list, recent) = ShowWindow(["/games/a.tokens.json"]);

        Rows(list)[0].Focus();
        Ui.Settle();
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        window.KeyRelease(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Ui.Settle();

        recent.Paths.ShouldBeEmpty();
        list.IsVisible.ShouldBeFalse();
    });

    [Fact]
    public Task Every_button_has_a_name_for_screen_readers() => Headless.Run(() =>
    {
        var (_, list, _) = ShowWindow(["/games/a.tokens.json"]);

        foreach (var button in list.GetVisualDescendants().OfType<Button>())
        {
            ControlAutomationPeer.CreatePeerForElement(button).GetName().ShouldContain("a.tokens.json", Case.Sensitive);
        }
    });

    private static (Window Window, RecentFilesList List, RecentFiles Recent) ShowWindow(string[] added, Func<string, bool>? exists = null)
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);
        foreach (var path in added)
        {
            recent.Add(path);
        }

        var list = new RecentFilesList { Width = 480 };
        list.Bind(recent, exists ?? (_ => true));
        var window = new Window { Width = 800, Height = 600, Content = list };
        window.Show();
        Ui.Settle();
        return (window, list, recent);
    }

    private static List<Button> Rows(RecentFilesList list) =>
        list.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "OpenRecentButton").ToList();
}

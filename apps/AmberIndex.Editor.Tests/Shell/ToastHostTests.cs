using System;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The toast host shows the queue's toasts bottom right, with their action and close buttons.</summary>
public sealed class ToastHostTests
{
    [Fact]
    public Task A_toast_appears_with_its_message_and_leaves_when_its_time_is_up() => Headless.Run(() =>
    {
        var (window, host, clock) = ShowWindow();

        host.Show(ToastKind.Success, "Saved game.tokens.json");
        Ui.Settle();

        Cards(host).Count.ShouldBe(1);
        Texts(host).ShouldContain("Saved game.tokens.json");
        host.Bounds.Right.ShouldBeGreaterThan(window.Bounds.Width - 40);
        host.Bounds.Bottom.ShouldBeGreaterThan(window.Bounds.Height - 40);

        clock.Advance(ToastQueue.DurationFor(ToastKind.Success));
        Ui.Settle();

        Cards(host).ShouldBeEmpty();
    });

    [Fact]
    public Task The_action_button_runs_the_action_and_closes_the_toast() => Headless.Run(() =>
    {
        var (window, host, _) = ShowWindow();
        var undone = 0;
        host.Show(ToastKind.Info, "Deleted Enemy.Speed", "Undo", () => undone++);
        Ui.Settle();

        var action = host.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ActionButton");
        window.Click(action);

        undone.ShouldBe(1);
        Cards(host).ShouldBeEmpty();
    });

    [Fact]
    public Task The_close_button_closes_the_toast() => Headless.Run(() =>
    {
        var (window, host, _) = ShowWindow();
        host.Show(ToastKind.Error, "Could not save game.tokens.json");
        Ui.Settle();

        host.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ActionButton" && b.IsEffectivelyVisible).ShouldBeFalse();
        window.Click(host.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CloseToastButton"));

        Cards(host).ShouldBeEmpty();
    });

    [Fact]
    public Task Hovering_the_toasts_pauses_their_countdown() => Headless.Run(() =>
    {
        var (window, host, clock) = ShowWindow();
        host.Show(ToastKind.Info, "Copied Enemy.Speed");
        Ui.Settle();
        var card = Cards(host).Single();

        var middle = card.TranslatePoint(new Point(card.Bounds.Width / 2, card.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseMove(middle);
        Ui.Settle();
        clock.Advance(TimeSpan.FromMinutes(1));
        Ui.Settle();
        Cards(host).Count.ShouldBe(1);

        window.MouseMove(new Point(5, 5));
        Ui.Settle();
        clock.Advance(ToastQueue.DurationFor(ToastKind.Info));
        Ui.Settle();
        Cards(host).ShouldBeEmpty();
    });

    [Fact]
    public Task Screen_readers_hear_each_toast_and_errors_at_once() => Headless.Run(() =>
    {
        var (_, host, _) = ShowWindow();
        host.Show(ToastKind.Info, "Copied Enemy.Speed");
        host.Show(ToastKind.Error, "Could not save");
        Ui.Settle();

        var cards = Cards(host);
        AutomationProperties.GetLiveSetting(cards[0]).ShouldBe(AutomationLiveSetting.Polite);
        AutomationProperties.GetLiveSetting(cards[1]).ShouldBe(AutomationLiveSetting.Assertive);
        ControlAutomationPeer.CreatePeerForElement(cards[1]).GetName().ShouldContain("Could not save", Case.Sensitive);
        foreach (var button in host.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible))
        {
            ControlAutomationPeer.CreatePeerForElement(button).GetName().ShouldNotBeNullOrWhiteSpace();
        }
    });

    private static (Window Window, ToastHost Host, ManualScheduler Clock) ShowWindow()
    {
        var clock = new ManualScheduler();
        var host = new ToastHost { Queue = new ToastQueue(clock) };
        var window = new Window { Width = 1000, Height = 700, Content = new Panel { Children = { host } } };
        window.Show();
        Ui.Settle();
        return (window, host, clock);
    }

    private static System.Collections.Generic.List<Border> Cards(ToastHost host) =>
        host.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("toast")).ToList();

    private static System.Collections.Generic.List<string?> Texts(ToastHost host) =>
        host.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
}

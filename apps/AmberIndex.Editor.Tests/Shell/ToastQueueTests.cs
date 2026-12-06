using System;
using System.Linq;
using AmberIndex.Editor.Shell;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>Toasts: brief notices that dismiss themselves, pause while the pointer is over them, and offer an action.</summary>
public sealed class ToastQueueTests
{
    [Fact]
    public void A_toast_dismisses_itself_after_its_kind_s_duration()
    {
        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);

        var toast = toasts.Show(ToastKind.Success, "Saved game.tokens.json");

        toasts.Items.ShouldBe([toast]);
        clock.Advance(ToastQueue.DurationFor(ToastKind.Success) - TimeSpan.FromMilliseconds(1));
        toasts.Items.ShouldBe([toast]);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        toasts.Items.ShouldBeEmpty();
        toast.IsDismissed.ShouldBeTrue();
    }

    [Fact]
    public void Errors_and_toasts_with_an_action_stay_longer_than_plain_notices()
    {
        ToastQueue.DurationFor(ToastKind.Error).ShouldBeGreaterThan(ToastQueue.DurationFor(ToastKind.Info));
        ToastQueue.DurationFor(ToastKind.Warning).ShouldBeGreaterThan(ToastQueue.DurationFor(ToastKind.Info));

        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);
        toasts.Show(ToastKind.Info, "Deleted Enemy.Speed", "Undo", () => { });
        clock.Advance(ToastQueue.DurationFor(ToastKind.Info));
        toasts.Items.Count.ShouldBe(1);
    }

    [Fact]
    public void The_action_runs_once_and_dismisses_the_toast()
    {
        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);
        var undone = 0;
        var toast = toasts.Show(ToastKind.Info, "Deleted Enemy.Speed", "Undo", () => undone++);

        toast.HasAction.ShouldBeTrue();
        toast.ActionText.ShouldBe("Undo");
        toast.RunAction();
        toast.RunAction();

        undone.ShouldBe(1);
        toasts.Items.ShouldBeEmpty();
        clock.Pending.ShouldBe(0);
    }

    [Fact]
    public void Pausing_stops_the_countdown_and_resuming_continues_it_with_the_time_left()
    {
        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);
        var toast = toasts.Show(ToastKind.Info, "Copied Enemy.Speed");
        var duration = ToastQueue.DurationFor(ToastKind.Info);

        clock.Advance(duration / 2);
        toasts.Pause();
        clock.Advance(duration * 10);
        toasts.Items.ShouldBe([toast]);

        toasts.Resume();
        clock.Advance((duration / 2) - TimeSpan.FromMilliseconds(1));
        toasts.Items.ShouldBe([toast]);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        toasts.Items.ShouldBeEmpty();
    }

    [Fact]
    public void A_toast_shown_while_paused_waits_for_the_resume()
    {
        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);
        toasts.Pause();
        toasts.Show(ToastKind.Warning, "Reloaded with 2 problems");

        clock.Advance(TimeSpan.FromMinutes(5));
        toasts.Items.Count.ShouldBe(1);

        toasts.Resume();
        clock.Advance(ToastQueue.DurationFor(ToastKind.Warning));
        toasts.Items.ShouldBeEmpty();
    }

    [Fact]
    public void Only_the_newest_toasts_stay_on_screen()
    {
        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);

        for (var i = 0; i < ToastQueue.MaxVisible + 2; i++)
        {
            toasts.Show(ToastKind.Info, "Notice " + i);
        }

        toasts.Items.Count.ShouldBe(ToastQueue.MaxVisible);
        toasts.Items[^1].Message.ShouldBe("Notice " + (ToastQueue.MaxVisible + 1));
        toasts.Items[0].Message.ShouldBe("Notice 2");
        clock.Pending.ShouldBe(ToastQueue.MaxVisible);
    }

    [Fact]
    public void Closing_a_toast_by_hand_cancels_its_countdown()
    {
        var clock = new ManualScheduler();
        var toasts = new ToastQueue(clock);
        var toast = toasts.Show(ToastKind.Error, "Could not save");

        toast.Dismiss();

        toasts.Items.ShouldBeEmpty();
        clock.Pending.ShouldBe(0);
        toasts.Items.Any().ShouldBeFalse();
    }
}

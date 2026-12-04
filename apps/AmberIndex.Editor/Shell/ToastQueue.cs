namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.ObjectModel;

/// <summary>
/// The toasts on screen, oldest first: each dismisses itself after its kind's duration (longer for warnings, errors and
/// toasts with an action), the countdown pauses while the pointer or the keyboard is on the stack, and only the newest
/// <see cref="MaxVisible"/> stay. <see cref="ToastHost"/> shows them.
/// </summary>
/// <param name="scheduler">The clock and timers: <see cref="DispatcherShellScheduler"/>, or a fake in tests.</param>
public sealed class ToastQueue(IShellScheduler scheduler)
{
    /// <summary>The most toasts on screen at once.</summary>
    public const int MaxVisible = 4;

    private static readonly TimeSpan ActionDuration = TimeSpan.FromSeconds(8);

    /// <summary>Gets the toasts on screen, oldest first.</summary>
    public ObservableCollection<Toast> Items { get; } = [];

    /// <summary>Gets whether the countdowns are paused.</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Gets how long a toast of the kind stays.</summary>
    public static TimeSpan DurationFor(ToastKind kind) => kind switch
    {
        ToastKind.Warning => TimeSpan.FromSeconds(6),
        ToastKind.Error => TimeSpan.FromSeconds(8),
        _ => TimeSpan.FromSeconds(4),
    };

    /// <summary>Shows a toast.</summary>
    /// <param name="kind">What it reports.</param>
    /// <param name="message">The message.</param>
    /// <param name="actionText">The action button's text (such as "Undo"), or <see langword="null"/> for none.</param>
    /// <param name="action">What the action button does.</param>
    public Toast Show(ToastKind kind, string message, string? actionText = null, Action? action = null)
    {
        ArgumentNullException.ThrowIfNull(message);

        // An action needs time to be read and reached.
        var duration = DurationFor(kind);
        if (actionText is not null && duration < ActionDuration)
        {
            duration = ActionDuration;
        }

        var toast = new Toast(this, kind, message, actionText, action, duration);
        Items.Add(toast);
        while (Items.Count > MaxVisible)
        {
            Dismiss(Items[0]);
        }

        if (!IsPaused)
        {
            Start(toast);
        }

        return toast;
    }

    /// <summary>Stops every countdown (the pointer or the keyboard is on the toasts).</summary>
    public void Pause()
    {
        if (IsPaused)
        {
            return;
        }

        IsPaused = true;
        var now = scheduler.Now;
        foreach (var toast in Items)
        {
            if (toast.Timer is { } timer)
            {
                timer.Dispose();
                toast.Timer = null;
                toast.Remaining -= now - toast.StartedAt;
            }
        }
    }

    /// <summary>Continues every countdown with the time it had left.</summary>
    public void Resume()
    {
        if (!IsPaused)
        {
            return;
        }

        IsPaused = false;
        foreach (var toast in Items)
        {
            Start(toast);
        }
    }

    internal void Dismiss(Toast toast)
    {
        if (toast.IsDismissed)
        {
            return;
        }

        toast.IsDismissed = true;
        toast.Timer?.Dispose();
        toast.Timer = null;
        Items.Remove(toast);
    }

    private void Start(Toast toast)
    {
        toast.StartedAt = scheduler.Now;
        toast.Timer = scheduler.Schedule(toast.Remaining > TimeSpan.Zero ? toast.Remaining : TimeSpan.Zero, toast.Dismiss);
    }
}

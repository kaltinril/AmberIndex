namespace AmberIndex.Editor.Shell;

using System;

/// <summary>
/// A clock and one-shot timers for the shell's timed behavior (toasts dismissing themselves), injectable so tests move
/// time by hand instead of waiting. <see cref="DispatcherShellScheduler"/> is the real one, on the UI thread.
/// </summary>
public interface IShellScheduler
{
    /// <summary>Gets the time on a monotonic clock.</summary>
    TimeSpan Now { get; }

    /// <summary>Runs the callback on the UI thread after the delay; disposing the result cancels it.</summary>
    IDisposable Schedule(TimeSpan delay, Action callback);
}

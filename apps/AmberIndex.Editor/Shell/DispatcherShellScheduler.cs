namespace AmberIndex.Editor.Shell;

using System;
using System.Diagnostics;
using Avalonia.Threading;

/// <summary>The real <see cref="IShellScheduler"/>: a monotonic clock and one-shot dispatcher timers on the UI thread.</summary>
public sealed class DispatcherShellScheduler : IShellScheduler
{
    private readonly long start = Stopwatch.GetTimestamp();

    /// <summary>Gets the shared instance.</summary>
    public static DispatcherShellScheduler Instance { get; } = new();

    /// <inheritdoc/>
    public TimeSpan Now => Stopwatch.GetElapsedTime(start);

    /// <inheritdoc/>
    public IDisposable Schedule(TimeSpan delay, Action callback) => DispatcherTimer.RunOnce(callback, delay);
}

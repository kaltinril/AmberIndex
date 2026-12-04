using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Editor.Shell;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>A scheduler whose time moves only when a test advances it: no timers, no waiting.</summary>
internal sealed class ManualScheduler : IShellScheduler
{
    private readonly List<Entry> entries = [];

    public TimeSpan Now { get; private set; }

    /// <summary>Gets how many scheduled callbacks have neither run nor been cancelled.</summary>
    public int Pending => entries.Count;

    public IDisposable Schedule(TimeSpan delay, Action callback)
    {
        var entry = new Entry(Now + delay, callback, entries);
        entries.Add(entry);
        return entry;
    }

    /// <summary>Moves time forward, running every callback that falls due, in order.</summary>
    public void Advance(TimeSpan by)
    {
        var until = Now + by;
        while (entries.Where(e => e.Due <= until).OrderBy(e => e.Due).FirstOrDefault() is { } next)
        {
            Now = next.Due;
            entries.Remove(next);
            next.Callback();
        }

        Now = until;
    }

    private sealed class Entry(TimeSpan due, Action callback, List<Entry> owner) : IDisposable
    {
        public TimeSpan Due { get; } = due;

        public Action Callback { get; } = callback;

        public void Dispose() => owner.Remove(this);
    }
}

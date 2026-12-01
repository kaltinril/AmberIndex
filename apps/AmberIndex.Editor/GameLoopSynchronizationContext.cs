namespace AmberIndex.Editor;

using System;
using System.Collections.Concurrent;
using System.Threading;

/// <summary>
/// Runs posted continuations on the game thread, once per frame. KNI DesktopGL installs no synchronization context, so
/// without one an awaited file read would resume the editor view model, and raise its PropertyChanged, on a thread-pool
/// thread while the game loop reads the same state.
/// </summary>
internal sealed class GameLoopSynchronizationContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> pending = new();
    private readonly int gameThread = Environment.CurrentManagedThreadId;

    public override void Post(SendOrPostCallback d, object? state) => pending.Enqueue((d, state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (Environment.CurrentManagedThreadId != gameThread)
        {
            throw new NotSupportedException("Only the game thread can run work synchronously on the game loop.");
        }

        d(state);
    }

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Runs what was posted before this call, on the game thread; work posted while running waits a frame.</summary>
    public void RunPending()
    {
        for (var count = pending.Count; count > 0 && pending.TryDequeue(out var item); count--)
        {
            item.Callback(item.State);
        }
    }
}

#if NET
using System;

namespace AmberIndex.Tests.Support;

/// <summary>Measures what code allocates on the test thread, for the exact allocation tests (net10.0 only).</summary>
/// <remarks>
/// The runtime itself can allocate on the test thread the first times code runs: tiered compilation promotes a hot loop
/// while it runs (on-stack replacement) and installs call-counting stubs, and either may be charged to the thread. So the
/// whole measured action runs once to warm, which leaves its loop already compiled at its final tier, and then is
/// measured up to <c>attempts</c> times, keeping the least. A real allocation in the code under test happens on every
/// run, so the least still shows it; a one-off allocation by the runtime does not survive three runs.
/// </remarks>
internal static class Allocation
{
    /// <summary>
    /// Returns the fewest bytes <paramref name="action"/> allocated on this thread over up to <paramref name="attempts"/>
    /// runs after one warm-up run, stopping early once a run allocates no more than <paramref name="bound"/>.
    /// </summary>
    public static long Least(Action action, int attempts = 3, long bound = 0)
    {
        action();
        var least = long.MaxValue;
        for (var attempt = 0; attempt < attempts && least > bound; attempt++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            action();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return least;
    }
}
#endif

using System;
using System.Threading.Tasks;
using Shouldly;

namespace AmberIndex.Tests.Support;

/// <summary>Runs work that must finish, failing the test instead of hanging it when the work does not end.</summary>
internal static class Guard
{
    /// <summary>
    /// The bound every work test passes: long enough that a parallel full suite on a loaded machine never reaches it, so it
    /// catches only a hang; how much work the code does is checked by counting (allocation, visits), never by this.
    /// </summary>
    public const int HangSeconds = 120;

    /// <summary>
    /// Returns <paramref name="work"/>'s result, or fails when it runs past <paramref name="seconds"/>. A generous bound,
    /// not a timing: it only stops a hang from stalling the run (the work keeps its thread until the process ends).
    /// </summary>
    public static T Within<T>(int seconds, Func<T> work)
    {
        var task = Task.Run(work);
        task.Wait(TimeSpan.FromSeconds(seconds)).ShouldBeTrue($"the work did not finish within {seconds} s");
        return task.Result;
    }
}

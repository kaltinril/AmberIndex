using System;
using System.Linq;
using System.Threading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.7 (public API draft 4; object model section 6, "Why the swap is atomic"): readers on several threads during repeated
/// reloads always see one whole state per read, never a mix: a handle's value with its own generation, a listing whose
/// entries all come from one content, and an error list that is one content's list. A fixed number of reloads and a
/// timeout; nothing sleeps.
/// </summary>
public sealed class ThreadSafetyTests
{
    private const int Reloads = 400;
    private const int Readers = 4;

    // Content A (odd generations) and B (even ones): every token's value and description differ, and only B has an error.
    private static readonly string A = Content(1, "one", bad: false);
    private static readonly string B = Content(2, "two", bad: true);

    [Fact]
    public void Concurrent_readers_see_whole_states_during_reloads()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(A));
        var handle = tokens.Single("g.t0");
        handle.State.Generation.ShouldBe(1);
        var done = 0;
        var failures = 0;

        var readers = Enumerable.Range(0, Readers).Select(_ => new Thread(() =>
        {
            while (Volatile.Read(ref done) == 0)
            {
                var state = handle.State;
                if (state.Value != (state.Generation % 2 == 1 ? 1f : 2f))
                {
                    Interlocked.Increment(ref failures);
                }

                var descriptions = tokens.GetTokens().Where(t => !t.IsGroup).Select(t => t.Description).Distinct().ToList();
                if (descriptions.Count != 1)
                {
                    Interlocked.Increment(ref failures);
                }

                var errors = tokens.Errors;
                if (errors.Count > 1 || (errors.Count == 1 && errors[0].Path != "bad"))
                {
                    Interlocked.Increment(ref failures);
                }
            }
        })).ToArray();
        var writer = new Thread(() =>
        {
            for (var i = 0; i < Reloads; i++)
            {
                tokens.Reload(0, i % 2 == 0 ? B : A);
            }
        });

        foreach (var reader in readers)
        {
            reader.Start();
        }

        writer.Start();
        writer.Join(TimeSpan.FromMinutes(2)).ShouldBeTrue("the reloads did not finish in time");
        Volatile.Write(ref done, 1);
        foreach (var reader in readers)
        {
            reader.Join(TimeSpan.FromMinutes(1)).ShouldBeTrue("a reader did not stop in time");
        }

        failures.ShouldBe(0);
        handle.State.Generation.ShouldBe(Reloads + 1);
    }

    private static string Content(int value, string description, bool bad)
    {
        var tokens = string.Join(", ", Enumerable.Range(0, 50).Select(i => $"\"t{i}\": {{\"$value\": {value}, \"$description\": \"{description}\"}}"));
        return "{\"$type\": \"number\", \"g\": {" + tokens + "}" + (bad ? ", \"bad\": {\"$value\": \"x\", \"$description\": \"" + description + "\"}" : string.Empty) + "}";
    }
}

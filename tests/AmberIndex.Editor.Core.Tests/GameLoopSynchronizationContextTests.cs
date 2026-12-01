using System;
using System.Collections.Generic;
using System.Threading;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>T04.3.4: the editor app's <see cref="GameLoopSynchronizationContext"/> runs posted work on the game thread, once per frame.</summary>
public sealed class GameLoopSynchronizationContextTests
{
    [Fact]
    public void Work_posted_from_another_thread_runs_on_the_thread_that_calls_RunPending()
    {
        var context = new GameLoopSynchronizationContext();
        int? ranOn = null;

        var poster = new Thread(() => context.Post(_ => ranOn = Environment.CurrentManagedThreadId, null));
        poster.Start();
        poster.Join();

        ranOn.ShouldBeNull();
        context.RunPending();
        ranOn.ShouldBe(Environment.CurrentManagedThreadId);
    }

    [Fact]
    public void Work_posted_while_RunPending_runs_waits_for_the_next_call()
    {
        var context = new GameLoopSynchronizationContext();
        var ran = new List<string>();
        context.Post(_ =>
        {
            ran.Add("first");
            context.Post(_ => ran.Add("posted during the frame"), null);
        }, null);

        context.RunPending();
        ran.ShouldBe(["first"]);

        context.RunPending();
        ran.ShouldBe(["first", "posted during the frame"]);
    }

    [Fact]
    public void A_callback_that_throws_leaves_the_rest_queued_in_order()
    {
        var context = new GameLoopSynchronizationContext();
        var ran = new List<string>();
        context.Post(_ => throw new InvalidOperationException("boom"), null);
        context.Post(state => ran.Add((string)state!), "second");
        context.Post(state => ran.Add((string)state!), "third");

        Should.Throw<InvalidOperationException>(context.RunPending).Message.ShouldBe("boom");
        ran.ShouldBeEmpty();

        context.RunPending();
        ran.ShouldBe(["second", "third"]);
    }

    [Fact]
    public void Send_runs_inline_on_the_game_thread_and_is_refused_from_any_other()
    {
        var context = new GameLoopSynchronizationContext();
        var ran = false;

        context.Send(_ => ran = true, null);
        ran.ShouldBeTrue();

        Exception? refused = null;
        var other = new Thread(() => refused = Record.Exception(() => context.Send(_ => { }, null)));
        other.Start();
        other.Join();

        refused.ShouldBeOfType<NotSupportedException>();
    }
}

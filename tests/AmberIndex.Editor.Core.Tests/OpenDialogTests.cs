using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Desktop;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// T04.3.2: the desktop head's side of the open picker. The picker itself is Avalonia's (the system's dialog); these check
/// when the head asks for it, without showing one.
/// </summary>
public sealed class OpenDialogTests
{
    [Fact]
    public async Task The_command_line_file_opens_first_without_asking()
    {
        var asked = 0;
        var access = new CommandLineFileAccess(["C:/game/game.tokens.json"], _ => { asked++; return Task.FromResult<string?>("C:/other.tokens.json"); }, NoSaveDialog);

        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/game/game.tokens.json");
        asked.ShouldBe(0);
    }

    [Fact]
    public async Task Several_command_line_files_open_in_order_one_per_open_and_then_the_dialog_asks()
    {
        var asked = 0;
        var access = new CommandLineFileAccess(["C:/base.tokens.json", "C:/hard.tokens.json"], _ => { asked++; return Task.FromResult<string?>("C:/picked.tokens.json"); }, NoSaveDialog);

        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/base.tokens.json");
        access.HasStartupFile.ShouldBeTrue();
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/hard.tokens.json");
        access.HasStartupFile.ShouldBeFalse();
        asked.ShouldBe(0);
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/picked.tokens.json");
        asked.ShouldBe(1);
    }

    [Fact]
    public async Task Forgotten_command_line_files_leave_the_next_open_to_the_dialog()
    {
        var access = new CommandLineFileAccess(["C:/base.tokens.json", "C:/hard.tokens.json"], _ => Task.FromResult<string?>("C:/picked.tokens.json"), NoSaveDialog);
        await access.ChoosePathAsync(TestContext.Current.CancellationToken);

        access.ForgetStartupFiles();

        access.HasStartupFile.ShouldBeFalse();
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/picked.tokens.json");
    }

    [Fact]
    public async Task Every_later_open_asks_through_the_dialog()
    {
        var answers = new Queue<string?>(["C:/second.tokens.json", null]);
        var asked = 0;
        var access = new CommandLineFileAccess(["C:/first.tokens.json"], _ => { asked++; return Task.FromResult(answers.Dequeue()); }, NoSaveDialog);

        await access.ChoosePathAsync(TestContext.Current.CancellationToken);
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/second.tokens.json");
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
        asked.ShouldBe(2);
    }

    [Fact]
    public async Task Without_a_command_line_file_the_first_open_asks()
    {
        CancellationToken passed = default;
        var access = new CommandLineFileAccess([], token => { passed = token; return Task.FromResult<string?>("C:/picked.tokens.json"); }, NoSaveDialog);

        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/picked.tokens.json");
        passed.ShouldBe(TestContext.Current.CancellationToken);
    }

    private static Task<string?> NoSaveDialog(string suggestedName, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Opening must not ask the save dialog.");
}

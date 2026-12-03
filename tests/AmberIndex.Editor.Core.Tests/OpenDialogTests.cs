using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Desktop;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// T04.3.2: the desktop head's side of the open dialog. The dialog itself is the operating system's; these check when the
/// head asks for it and what it makes of the answer, without showing one.
/// </summary>
public sealed class OpenDialogTests
{
    [Fact]
    public async Task The_command_line_file_opens_first_without_asking()
    {
        var asked = 0;
        var access = new CommandLineFileAccess("C:/game/game.tokens.json", _ => { asked++; return Task.FromResult<string?>("C:/other.tokens.json"); }, NoSaveDialog);

        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/game/game.tokens.json");
        asked.ShouldBe(0);
    }

    [Fact]
    public async Task Every_later_open_asks_through_the_dialog()
    {
        var answers = new Queue<string?>(["C:/second.tokens.json", null]);
        var asked = 0;
        var access = new CommandLineFileAccess("C:/first.tokens.json", _ => { asked++; return Task.FromResult(answers.Dequeue()); }, NoSaveDialog);

        await access.ChoosePathAsync(TestContext.Current.CancellationToken);
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/second.tokens.json");
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
        asked.ShouldBe(2);
    }

    [Fact]
    public async Task Without_a_command_line_file_the_first_open_asks()
    {
        CancellationToken passed = default;
        var access = new CommandLineFileAccess(null, token => { passed = token; return Task.FromResult<string?>("C:/picked.tokens.json"); }, NoSaveDialog);

        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/picked.tokens.json");
        passed.ShouldBe(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(0, "/home/me/game.tokens.json\n", "/home/me/game.tokens.json")]
    [InlineData(0, "C:\\game\\game.tokens.json\r\n", "C:\\game\\game.tokens.json")]
    [InlineData(0, "/Users/me/My Tokens/game.tokens.json", "/Users/me/My Tokens/game.tokens.json")]
    [InlineData(1, "", null)]
    [InlineData(1, "/home/me/game.tokens.json\n", null)]
    [InlineData(0, "\n", null)]
    [InlineData(0, "", null)]
    public void A_dialog_program_answers_with_its_exit_code_and_output(int exitCode, string output, string? expected) =>
        NativeOpenDialog.ProgramResult(exitCode, output).ShouldBe(expected);

    [Fact]
    public void The_Windows_dialog_gives_the_chosen_path() =>
        NativeOpenDialog.WindowsResult(chosen: true, "C:\\game\\game.tokens.json", extendedError: 0).ShouldBe("C:\\game\\game.tokens.json");

    [Fact]
    public void A_cancelled_Windows_dialog_opens_nothing() =>
        NativeOpenDialog.WindowsResult(chosen: false, path: null, extendedError: 0).ShouldBeNull();

    [Fact]
    public void A_failed_Windows_dialog_is_an_error_naming_its_code() =>
        Should.Throw<Win32Exception>(() => NativeOpenDialog.WindowsResult(chosen: false, path: null, extendedError: 0x3003))
            .NativeErrorCode.ShouldBe(0x3003);

    private static Task<string?> NoSaveDialog(string suggestedName, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Opening must not ask the save dialog.");
}

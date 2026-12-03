using System;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Desktop;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// T21.1.2: the desktop head's side of the save dialog. The dialog itself is the operating system's; these check when the
/// head asks for it and what it hands it, without showing one.
/// </summary>
public sealed class SaveDialogTests
{
    private static readonly byte[] Content = "{}\n"u8.ToArray();

    [Fact]
    public async Task Save_as_asks_the_save_dialog_with_the_suggested_name_and_a_cancel_writes_nothing()
    {
        string? suggested = null;
        CancellationToken passed = default;
        var access = new CommandLineFileAccess(
            "C:/game/game.tokens.json",
            _ => throw new InvalidOperationException("Save as must not ask the open dialog."),
            (name, token) => { suggested = name; passed = token; return Task.FromResult<string?>(null); });

        (await access.SaveAsAsync("untitled.tokens.json", Content, TestContext.Current.CancellationToken)).ShouldBeNull();

        suggested.ShouldBe("untitled.tokens.json");
        passed.ShouldBe(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Save_as_leaves_the_command_line_file_for_the_next_open()
    {
        var access = new CommandLineFileAccess("C:/game/game.tokens.json", _ => Task.FromResult<string?>("C:/other.tokens.json"), (_, _) => Task.FromResult<string?>(null));

        await access.SaveAsAsync("untitled.tokens.json", Content, TestContext.Current.CancellationToken);

        access.HasStartupFile.ShouldBeTrue();
        (await access.ChoosePathAsync(TestContext.Current.CancellationToken)).ShouldBe("C:/game/game.tokens.json");
    }

    [Theory]
    [InlineData("untitled.tokens.json", "\"untitled.tokens.json\"")]
    [InlineData("my \"game\".tokens.json", "\"my \\\"game\\\".tokens.json\"")]
    [InlineData("back\\slash.json", "\"back\\\\slash.json\"")]
    [InlineData("\" & (do shell script \"x\") & \"", "\"\\\" & (do shell script \\\"x\\\") & \\\"\"")]
    public void The_macOS_dialog_gets_the_suggested_name_as_one_AppleScript_string(string name, string expected) =>
        NativeSaveDialog.AppleScriptText(name).ShouldBe(expected);
}

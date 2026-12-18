using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// F19.7 through the view: a layer's file changed outside the editor reloads with a toast; over unsaved changes the prompt
/// card asks first, the keyboard on Keep my version; a deleted file is said in a warning toast and stays open. The
/// desktop head's watcher says what the disk holds; here the test does.
/// </summary>
public sealed class ExternalChangePromptTests
{
    private static readonly byte[] Changed = Encoding.UTF8.GetBytes(Fixtures.Game.Replace("120", "150"));

    private static async Task<(MainViewModel ViewModel, MainWindow Window)> OpenAsync()
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel, Ui.Shell());
        (await viewModel.OpenAsync()).ShouldBeTrue();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        return (viewModel, window);
    }

    private static byte[] Bytes(MainViewModel viewModel) => viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();

    [Fact]
    public Task A_file_with_no_unsaved_changes_reloads_and_a_toast_says_so() => Headless.Run(async () =>
    {
        var (viewModel, _) = await OpenAsync();

        (await viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], Changed)).ShouldBe(ExternalChange.Reloaded);

        Bytes(viewModel).ShouldBe(Changed);
        viewModel.IsPromptOpen.ShouldBeFalse();
        viewModel.Toasts.Items.ShouldContain(t => t.Message == "Reloaded game.tokens.json: it changed on disk");
    });

    // The desktop head looks for outside changes on a timer; a look that fails is said once in a warning toast, never lost
    // and never repeated on every look, and the looks go on.
    [Fact]
    public Task A_failing_look_is_said_once_in_a_warning_toast_and_the_looks_go_on() => Headless.Run(async () =>
    {
        var (viewModel, _) = await OpenAsync();
        var looks = 0;
        Task Failing()
        {
            looks++;
            return Task.FromException(new IOException("The network share is gone."));
        }

        await viewModel.LookForExternalChangesAsync(Failing);
        await viewModel.LookForExternalChangesAsync(() => throw new IOException("The network share is gone."));
        await viewModel.LookForExternalChangesAsync(Failing);
        await viewModel.LookForExternalChangesAsync(() =>
        {
            looks++;
            return Task.CompletedTask;
        });

        looks.ShouldBe(3);
        viewModel.Toasts.Items.Where(t => t.IsWarning).Select(t => t.Message)
            .ShouldBe(["Could not look for changes made outside the editor: The network share is gone."]);
    });

    [Fact]
    public Task Over_unsaved_changes_the_card_asks_and_Escape_keeps_the_editor_s_version() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.EditValue("130").ShouldBeTrue();
        var mine = Bytes(viewModel);

        var applying = viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], Changed);
        Ui.Settle();

        viewModel.IsPromptOpen.ShouldBeTrue();
        window.Find<TextBlock>("PromptTitle").Text.ShouldBe("Reload game.tokens.json from disk?");
        window.Find<Button>("KeepButton").IsFocused.ShouldBeTrue();
        window.PressKey(Key.Escape);

        (await applying).ShouldBe(ExternalChange.KeptMine);
        Bytes(viewModel).ShouldBe(mine);
        viewModel.Editor.IsDirty.ShouldBeTrue();
        viewModel.Toasts.Items.ShouldContain(t => t.Message.StartsWith("Kept your version of game.tokens.json", System.StringComparison.Ordinal));
        (await viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], Changed)).ShouldBe(ExternalChange.None);
    });

    [Fact]
    public Task Over_unsaved_changes_Reload_from_disk_replaces_them() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        viewModel.Editor.EditValue("130").ShouldBeTrue();

        var applying = viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], Changed);
        Ui.Settle();
        window.Click(window.Find<Button>("DiscardButton"));

        (await applying).ShouldBe(ExternalChange.Reloaded);
        Bytes(viewModel).ShouldBe(Changed);
        viewModel.Editor.IsDirty.ShouldBeFalse();
    });

    [Fact]
    public Task A_deleted_file_is_said_in_a_warning_and_stays_open_unsaved() => Headless.Run(async () =>
    {
        var (viewModel, window) = await OpenAsync();
        var before = Bytes(viewModel);

        (await viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], null)).ShouldBe(ExternalChange.Missing);
        Ui.Settle();

        Bytes(viewModel).ShouldBe(before);
        viewModel.Toasts.Items.ShouldContain(t => t.IsWarning && t.Message.StartsWith("game.tokens.json was deleted or moved", System.StringComparison.Ordinal));
        window.Find<Control>("DirtyMarker").IsEffectivelyVisible.ShouldBeTrue();
    });

    [Fact]
    public Task A_change_while_another_question_is_shown_waits_for_it() => Headless.Run(async () =>
    {
        var (viewModel, _) = await OpenAsync();
        viewModel.Editor.EditValue("130").ShouldBeTrue();
        var closing = viewModel.CloseFileAsync();
        Ui.Settle();

        (await viewModel.ApplyExternalChangeAsync(viewModel.Editor.Layers[0], Changed)).ShouldBe(ExternalChange.Busy);

        viewModel.KeepCommand.Execute(null);
        (await closing).ShouldBeFalse();
        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldNotBe(Changed);
    });
}

using System;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// T04.7.1 through the view: closing the file or the window over unsaved changes asks first, with one prompt, and
/// keeping the changes cancels the close.
/// </summary>
public sealed class CloseTests
{
    [Fact]
    public Task Closing_the_window_with_unsaved_changes_asks_and_Keep_editing_cancels_the_close() => Headless.Run(async () =>
    {
        var (viewModel, window) = await DirtyWindowAsync();
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Close();
        Ui.Settle();

        closed.ShouldBeFalse();
        window.Find<Control>("PromptOverlay").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<TextBlock>("PromptText").Text.ShouldNotBeNull().ShouldContain("game.tokens.json", Case.Sensitive);

        window.Click(window.Find<Button>("KeepButton"));

        closed.ShouldBeFalse();
        window.Find<Control>("PromptOverlay").IsEffectivelyVisible.ShouldBeFalse();
        viewModel.Editor.IsDirty.ShouldBeTrue();
        viewModel.Editor.Document.ShouldNotBeNull();
    });

    [Fact]
    public Task Closing_the_window_with_unsaved_changes_and_choosing_Discard_closes_it() => Headless.Run(async () =>
    {
        var (_, window) = await DirtyWindowAsync();
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Close();
        Ui.Settle();
        window.Click(window.Find<Button>("DiscardButton"));

        closed.ShouldBeTrue();
    });

    [Fact]
    public Task Closing_the_window_with_no_unsaved_changes_asks_nothing() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Close();
        Ui.Settle();

        closed.ShouldBeTrue();
    });

    [Fact]
    public Task The_Close_button_asks_with_the_same_prompt_and_Discard_closes_only_the_file() => Headless.Run(async () =>
    {
        var (viewModel, window) = await DirtyWindowAsync();
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Click(window.Find<Button>("CloseButton"));
        window.Find<Control>("PromptOverlay").IsEffectivelyVisible.ShouldBeTrue();
        window.Click(window.Find<Button>("DiscardButton"));

        viewModel.Editor.Document.ShouldBeNull();
        window.Find<Control>("EmptyState").IsEffectivelyVisible.ShouldBeTrue();
        closed.ShouldBeFalse();
    });

    [Fact]
    public Task Opening_another_file_over_unsaved_changes_asks_and_Keep_editing_keeps_the_file() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game).Returns("other.tokens.json", Fixtures.Broken);
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("OpenButton"));
        window.Click(window.Find<Button>("KeepButton"));

        viewModel.Editor.FileName.ShouldBe("game.tokens.json");
        viewModel.Editor.IsDirty.ShouldBeTrue();
    });

    [Fact]
    public Task Closing_the_window_while_the_toolbar_s_prompt_waits_asks_no_second_question_and_stays_open() => Headless.Run(async () =>
    {
        var (viewModel, window) = await DirtyWindowAsync();
        var closed = false;
        window.Closed += (_, _) => closed = true;
        var prompts = 0;
        viewModel.PropertyChanged += (_, e) => prompts += e.PropertyName == nameof(MainViewModel.PromptText) ? 1 : 0;

        window.Click(window.Find<Button>("CloseButton"));
        window.Close();
        Ui.Settle();

        prompts.ShouldBe(1);
        closed.ShouldBeFalse();
        window.Find<Control>("PromptOverlay").IsEffectivelyVisible.ShouldBeTrue();

        window.Click(window.Find<Button>("DiscardButton"));

        viewModel.Editor.Document.ShouldBeNull();
        closed.ShouldBeFalse();
    });

    [Fact]
    public Task Closing_the_window_while_a_save_runs_is_refused_with_a_note_even_with_no_unsaved_changes_left() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        files.SaveGate = new TaskCompletionSource();
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Click(window.Find<Button>("SaveButton"));
        window.Close();
        Ui.Settle();

        closed.ShouldBeFalse();
        window.Find<Control>("PromptOverlay").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Wait for the save to finish, then close.");

        files.SaveGate.SetResult();
        Ui.Settle();
        window.Close();
        Ui.Settle();

        closed.ShouldBeTrue();
    });

    [Fact]
    public Task Cancelling_a_prompt_from_another_thread_updates_the_view_on_the_UI_thread() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess());
        Ui.ShowWindow(viewModel);
        var uiThread = Environment.CurrentManagedThreadId;
        using var cancel = new System.Threading.CancellationTokenSource();
        var answer = viewModel.ConfirmDiscardChangesAsync(["game.tokens.json"], cancel.Token);
        int? raisedOn = null;
        viewModel.PropertyChanged += (_, e) => raisedOn ??= e.PropertyName == nameof(MainViewModel.IsPromptOpen) ? Environment.CurrentManagedThreadId : null;

        await Task.Run(cancel.Cancel, TestContext.Current.CancellationToken);
        Ui.Settle();

        raisedOn.ShouldBe(uiThread);
        (await answer).ShouldBeFalse();
        viewModel.IsPromptOpen.ShouldBeFalse();
    });

    private static async Task<(MainViewModel ViewModel, MainWindow Window)> DirtyWindowAsync()
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();
        return (viewModel, window);
    }
}

using System;
using System.IO;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// A file command that fails (a missing file, a picker the system cannot show, a save that throws) is reported in the
/// view and never ends the app or loses the open document.
/// </summary>
public sealed class FileCommandFailureTests
{
    [Fact]
    public Task An_open_that_throws_an_IOException_is_shown_on_the_start_card() => Headless.Run(() =>
    {
        var files = new FakeFileAccess { OpenFailure = new FileNotFoundException("Could not find file 'missing.tokens.json'.") };
        var window = Ui.ShowWindow(new MainViewModel(files));

        window.Click(window.Find<Button>("OpenButton"));

        window.Find<TextBlock>("OpenProblemText").Text.ShouldBe("Could not open the file: Could not find file 'missing.tokens.json'.");
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Could not open the file: Could not find file 'missing.tokens.json'.");
    });

    [Fact]
    public Task An_open_that_throws_NotSupportedException_is_shown_on_the_start_card() => Headless.Run(() =>
    {
        var files = new FakeFileAccess { OpenFailure = new NotSupportedException("The chosen file has no local path.") };
        var window = Ui.ShowWindow(new MainViewModel(files));

        window.Click(window.Find<Button>("OpenButton"));

        window.Find<TextBlock>("OpenProblemText").Text.ShouldBe("Could not open the file: The chosen file has no local path.");
    });

    [Fact]
    public Task An_open_that_throws_anything_else_keeps_the_edited_document_and_says_why() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        var edited = viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();
        files.OpenFailure = new InvalidOperationException("The desktop portal is not running.");

        window.Click(window.Find<Button>("OpenButton"));
        window.Click(window.Find<Button>("DiscardButton"));

        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(edited);
        viewModel.Editor.IsDirty.ShouldBeTrue();
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Could not open the file: The desktop portal is not running.");
    });

    [Fact]
    public Task A_save_that_throws_anything_else_keeps_the_changes_and_says_why() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        files.SaveFailure = new InvalidOperationException("The desktop portal is not running.");
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("SaveButton"));

        viewModel.Editor.IsDirty.ShouldBeTrue();
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Could not save: The desktop portal is not running.");
    });

    [Fact]
    public Task Save_and_Save_as_are_disabled_while_a_save_runs() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        files.SaveGate = new TaskCompletionSource();
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("SaveButton"));

        viewModel.Editor.IsSaving.ShouldBeTrue();
        window.Find<Button>("SaveButton").IsEffectivelyEnabled.ShouldBeFalse();
        window.Find<Button>("SaveAsButton").IsEffectivelyEnabled.ShouldBeFalse();
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Saving...");

        files.SaveGate.SetResult();
        Ui.Settle();

        window.Find<Button>("SaveButton").IsEffectivelyEnabled.ShouldBeTrue();
        window.Find<Button>("SaveAsButton").IsEffectivelyEnabled.ShouldBeTrue();
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Saved");
    });
}

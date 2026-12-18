using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// F04.6 through the view: typing into the editor's boxes and clicking its buttons gives the same bytes as the library
/// call the edit stands for. The raw JSON value box is under the inspector's Advanced section.
/// </summary>
public sealed class EditThroughViewTests
{
    [Fact]
    public Task Typing_a_number_and_clicking_Apply_gives_the_bytes_of_SetValue() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        OpenAdvanced(window);

        window.Type(window.Find<TextBox>("ValueBox"), "140");
        window.Click(window.Find<Button>("ApplyButton"));

        var expected = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        expected.SetValue("Enemy.Speed", 140L).Error.ShouldBeNull();
        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        window.Find<Control>("DirtyMarker").IsEffectivelyVisible.ShouldBeTrue();
    });

    [Fact]
    public Task Typing_an_alias_and_clicking_Apply_gives_the_bytes_of_SetAlias() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();
        OpenAdvanced(window);

        window.Type(window.Find<TextBox>("ValueBox"), "{Enemy.Speed}");
        window.Click(window.Find<Button>("ApplyButton"));

        var expected = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        expected.SetAlias("Enemy.Spread", "Enemy.Speed").Error.ShouldBeNull();
        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
    });

    [Fact]
    public Task A_refused_edit_shows_why_and_leaves_the_document_and_the_typed_text_alone() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        var before = viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes();
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        OpenAdvanced(window);

        window.Type(window.Find<TextBox>("ValueBox"), "fast");
        window.Click(window.Find<Button>("ApplyButton"));

        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(before);
        window.Find<TextBlock>("EditMessageText").Text.ShouldNotBeNull().ShouldContain("not a number", Case.Sensitive);
        window.Find<TextBox>("ValueBox").Text.ShouldBe("fast");
        window.Find<Control>("DirtyMarker").IsEffectivelyVisible.ShouldBeFalse();
    });

    [Fact]
    public Task Adding_a_token_through_the_dialog_gives_the_bytes_of_AddToken_and_selects_it() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy");
        Ui.Settle();

        window.Click(window.Find<Button>("AddButton"));
        window.Type(window.Find<TextBox>("AddNameBox"), "Jump");
        var number = window.Find<ContentControl>("AddValueHost").Content.ShouldBeOfType<AmberIndex.Editor.ValueEditors.NumberEditor>();
        window.Type(number.Field.TextBox, "300");
        window.Type(window.Find<TextBox>("AddDescriptionBox"), "Jump height");
        window.Click(window.Find<Button>("AddConfirmButton"));

        var expected = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        expected.AddToken("Enemy.Jump", null, "300", "Jump height").Error.ShouldBeNull();
        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(expected.ToUtf8Bytes());
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Jump");
        viewModel.IsAddOpen.ShouldBeFalse();
    });

    [Fact]
    public Task Renaming_through_the_name_box_gives_the_bytes_of_Rename() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();

        window.Type(window.Find<TextBox>("RenameBox"), "Pace");
        window.PressKey(Avalonia.Input.Key.Enter);

        // Enemy.Run names it, so the rename lists that alias first; Enter applies it.
        viewModel.IsPromptOpen.ShouldBeTrue();
        window.PressKey(Avalonia.Input.Key.Enter);

        var expected = new TokenSet();
        var document = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        expected.AddLayer(document);
        expected.Rename("Enemy.Speed", "Pace").Error.ShouldBeNull();
        viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(document.ToUtf8Bytes());
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");
    });

    [Fact]
    public Task Save_writes_the_edited_bytes_through_the_file_access() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("SaveButton"));

        files.Saves.Count.ShouldBe(1);
        files.Saves[0].Content.ShouldBe(viewModel.Editor.Document.ShouldNotBeNull().ToUtf8Bytes());
        window.Find<Control>("DirtyMarker").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<TextBlock>("StatusText").Text.ShouldBe("Saved");
    });

    [Fact]
    public Task A_save_that_fails_says_why_in_the_status_bar() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        files.SaveFailure = new System.IO.IOException("The disk is full.");
        var viewModel = new MainViewModel(files);
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        viewModel.Editor.EditValue("140").ShouldBeTrue();
        Ui.Settle();

        window.Click(window.Find<Button>("SaveButton"));

        window.Find<TextBlock>("StatusText").Text.ShouldBe("Could not save: The disk is full.");
        viewModel.Editor.IsDirty.ShouldBeTrue();
    });

    private static void OpenAdvanced(Window window)
    {
        window.Find<Expander>("AdvancedExpander").IsExpanded = true;
        Ui.Settle();
    }
}

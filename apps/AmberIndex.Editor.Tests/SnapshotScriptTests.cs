using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>The desktop head's --snapshot steps run through the same view model commands as the clicks they stand for.</summary>
public sealed class SnapshotScriptTests
{
    [Fact]
    public Task The_steps_select_edit_and_save_in_order() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        var viewModel = new MainViewModel(files);
        var script = new SnapshotScript { Open = true, Select = "Enemy.Speed", EditValue = "140", Save = true };

        await script.RunAsync(viewModel);

        var expected = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        expected.SetValue("Enemy.Speed", 140L).Error.ShouldBeNull();
        files.Saves.Count.ShouldBe(1);
        files.Saves[0].Content.ShouldBe(expected.ToUtf8Bytes());
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    });

    [Fact]
    public Task A_new_file_takes_an_added_group_and_token_and_saves_as() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().SavesAs("new.tokens.json");
        var viewModel = new MainViewModel(files);
        var script = new SnapshotScript { New = true, AddGroup = "Enemy", AddToken = "Speed", TokenType = "number", TokenValue = "120", SaveAs = true };

        await script.RunAsync(viewModel);

        viewModel.Editor.FileName.ShouldBe("new.tokens.json");
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        files.Saves.Count.ShouldBe(1);
        TokenDocument.Load(files.Saves[0].Content).Errors.ShouldBeEmpty();
    });

    [Fact]
    public Task Jumping_to_a_problem_selects_its_token_and_rename_and_delete_act_on_the_selection() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("broken.tokens.json", Fixtures.Broken));
        var script = new SnapshotScript { Open = true, JumpToError = 0 };

        await script.RunAsync(viewModel);
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Broken");

        await new SnapshotScript { Select = "Enemy.Speed", Rename = "Pace" }.RunAsync(viewModel);
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");

        await new SnapshotScript { Select = "Enemy.Broken", Delete = true }.RunAsync(viewModel);
        viewModel.Editor.Select("Enemy.Broken").ShouldBeFalse();
    });

    // Enemy.Run names Enemy.Speed, so the rename lists it first; the scripted step is the answer, and the save writes the
    // renamed file.
    [Fact]
    public Task A_rename_that_rewrites_references_is_applied_before_the_save() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game);
        var viewModel = new MainViewModel(files);
        var script = new SnapshotScript { Open = true, Select = "Enemy.Speed", Rename = "Pace", Save = true };

        (await script.RunAsync(viewModel)).ShouldBeTrue();

        var expected = TokenDocument.Load(Encoding.UTF8.GetBytes(Fixtures.Game));
        var set = new TokenSet();
        set.AddLayer(expected);
        set.Rename("Enemy.Speed", "Pace").Error.ShouldBeNull();
        viewModel.IsPromptOpen.ShouldBeFalse();
        files.Saves.ShouldHaveSingleItem().Content.ShouldBe(expected.ToUtf8Bytes());
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Pace");
    });

    [Fact]
    public Task A_named_file_that_does_not_open_fails_the_run() => Headless.Run(async () =>
    {
        var files = new FakeFileAccess { OpenFailure = new System.IO.FileNotFoundException("Could not find file 'missing.tokens.json'.") };
        var viewModel = new MainViewModel(files);

        (await new SnapshotScript { Open = true }.RunAsync(viewModel)).ShouldBeFalse();
        (await new SnapshotScript().RunAsync(viewModel)).ShouldBeTrue();
    });

    [Fact]
    public Task A_file_that_opens_passes_the_run() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));

        (await new SnapshotScript { Open = true }.RunAsync(viewModel)).ShouldBeTrue();
    });
}

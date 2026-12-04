using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The browser head asks before the tab closes while there are unsaved changes; it learns of them through
/// <see cref="UnsavedChanges.Observe"/>. The page's own prompt (beforeunload) needs a browser and is not tested here.
/// </summary>
public sealed class UnsavedChangesTests
{
    [Fact]
    public Task The_observer_hears_each_change_of_the_unsaved_state() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var reported = new List<bool>();
        UnsavedChanges.Observe(viewModel.Editor, reported.Add);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");

        viewModel.Editor.EditValue("140").ShouldBeTrue();
        (await viewModel.SaveAsync(saveAs: false)).ShouldBeTrue();

        reported.ShouldBe([true, false]);
    });
}

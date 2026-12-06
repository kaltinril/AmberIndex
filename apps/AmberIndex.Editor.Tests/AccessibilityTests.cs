using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>Every control a screen reader reaches in MainView has a name: buttons, tree rows and problem rows.</summary>
public sealed class AccessibilityTests
{
    [Fact]
    public Task Every_button_in_the_view_has_an_automation_name() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("broken.tokens.json", Fixtures.Broken));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var view = window.GetVisualDescendants().OfType<MainView>().Single();

        // Our own buttons, those in data templates included; a control template's parts (scroll bar arrows) are the theme's.
        var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b.TemplatedParent is null || b.Name == "ExpanderHeader").ToList();

        buttons.Count.ShouldBeGreaterThan(15);
        foreach (var button in buttons)
        {
            ControlAutomationPeer.CreatePeerForElement(button).GetName().ShouldNotBeNullOrWhiteSpace(button.Name ?? button.ToString());
        }
    });

    [Fact]
    public Task Tree_rows_are_named_by_their_path_and_problem_rows_by_their_kind_and_message() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("broken.tokens.json", Fixtures.Broken));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Broken");
        Ui.Settle();

        var row = window.Find<ListBox>("TokenTree").ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull();
        ControlAutomationPeer.CreatePeerForElement(row).GetName().ShouldBe("Enemy.Broken");

        var problem = window.Find<ListBox>("ProblemList").ContainerFromIndex(0).ShouldNotBeNull();
        var name = ControlAutomationPeer.CreatePeerForElement(problem).GetName();
        name.ShouldContain("MissingAliasTarget", Case.Sensitive);
        name.ShouldContain(viewModel.Problems[0].Message, Case.Sensitive);
    });
}

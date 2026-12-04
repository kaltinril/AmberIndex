using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>MainView shows the open file's tree, the selected node's details and the file's problems.</summary>
public sealed class MainViewTests
{
    [Fact]
    public Task With_no_file_open_the_view_offers_to_open_or_start_one() => Headless.Run(() =>
    {
        var window = Ui.ShowWindow(new MainViewModel(new FakeFileAccess()));

        window.Find<Control>("EmptyState").IsEffectivelyVisible.ShouldBeTrue();
        window.Find<Button>("SaveButton").IsEffectivelyEnabled.ShouldBeFalse();
        window.Find<Button>("CloseButton").IsEffectivelyEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task Opening_a_file_shows_its_top_level_groups_in_the_tree() => Headless.Run(() =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);

        window.Click(window.Find<Button>("OpenButton"));

        window.Find<Control>("EmptyState").IsEffectivelyVisible.ShouldBeFalse();
        window.Find<TextBlock>("FileNameText").Text.ShouldBe("game.tokens.json");
        var tree = window.Find<ListBox>("TokenTree");
        TreeNames(tree).ShouldBe(["Enemy", "color"]);
    });

    [Fact]
    public Task Clicking_a_token_in_the_tree_shows_its_details() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Roots[0].IsExpanded = true;
        Ui.Settle();

        window.Click(TreeLabel(window.Find<ListBox>("TokenTree"), "Speed"));

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        window.Find<SelectableTextBlock>("DetailsPath").Text.ShouldBe("Enemy.Speed");
        window.Find<ContentControl>("ValueEditorHost").Content.ShouldBeOfType<NumberEditor>().Field.TextBox.Text.ShouldBe("120");
        window.Find<TextBox>("DescriptionBox").Text.ShouldBe("Walk speed in pixels per second");
        window.Find<Expander>("AdvancedExpander").IsExpanded = true;
        Ui.Settle();
        window.Find<TextBox>("ValueBox").Text.ShouldBe("120");
    });

    [Fact]
    public Task An_alias_shows_as_written_with_the_value_it_resolves_to() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);

        viewModel.Editor.Select("Enemy.Run").ShouldBeTrue();
        Ui.Settle();

        window.Find<TextBlock>("AliasChipText").Text.ShouldBe("{Enemy.Speed}");
        window.Find<TextBlock>("ResolvedValueText").Text.ShouldBe("120");
        window.Find<Expander>("AdvancedExpander").IsExpanded = true;
        Ui.Settle();
        window.Find<TextBox>("ValueBox").Text.ShouldBe("{Enemy.Speed}");
    });

    [Fact]
    public Task Selecting_a_nested_token_from_the_view_model_expands_and_selects_it_in_the_tree() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);

        viewModel.Editor.Select("color.accent").ShouldBeTrue();
        Ui.Settle();

        var tree = window.Find<ListBox>("TokenTree");
        tree.SelectedItem.ShouldBeSameAs(viewModel.Editor.SelectedNode);
        TreeNames(tree).ShouldContain("accent");
    });

    [Fact]
    public Task The_problems_list_shows_every_problem_and_a_click_selects_its_token() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("broken.tokens.json", Fixtures.Broken));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();

        var problems = window.Find<ListBox>("ProblemList");
        var rows = problems.GetRealizedContainers().ToList();
        rows.Count.ShouldBe(viewModel.Editor.Errors.Count);
        rows.Count.ShouldBeGreaterThan(0);
        window.Find<TextBlock>("ProblemSummaryText").Text.ShouldBe(ProblemSummary.Format(rows.Count, 0));
        Texts(rows[0]).ShouldContain(t => t.Contains("MissingAliasTarget", System.StringComparison.Ordinal));

        window.Click((Control)rows[0]);

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Broken");
        window.Find<SelectableTextBlock>("DetailsPath").Text.ShouldBe("Enemy.Broken");
    });

    [Fact]
    public Task The_open_editor_renders_its_tree_into_the_frame() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("color.accent");
        Ui.Settle();

        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        frame.PixelSize.Width.ShouldBe(1280);
        frame.PixelSize.Height.ShouldBe(800);

        // The tree's rows draw text, icons and a swatch: a blank or background-only frame has a single color there.
        var tree = window.Find<ListBox>("TokenTree");
        var origin = tree.TranslatePoint(default, window).ShouldNotBeNull();
        Ui.DistinctColors(frame, (int)origin.X, (int)origin.Y, (int)tree.Bounds.Width, 120).ShouldBeGreaterThan(20);
    });

    [Fact]
    public Task A_group_s_chevron_expands_and_collapses_it() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");

        window.Click(Chevron(tree, "Enemy"));

        viewModel.Editor.Roots[0].IsExpanded.ShouldBeTrue();
        TreeNames(tree).ShouldBe(["Enemy", "Speed", "Spread", "Run", "color"]);

        window.Click(Chevron(tree, "Enemy"));

        TreeNames(tree).ShouldBe(["Enemy", "color"]);
    });

    [Fact]
    public Task Right_and_Left_expand_and_collapse_the_selected_group_and_Left_on_a_token_selects_its_group() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");
        tree.ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull().Focus();

        Press(window, Key.Right);
        viewModel.Editor.Roots[0].IsExpanded.ShouldBeTrue();

        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();
        Press(window, Key.Left);
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy");

        Press(window, Key.Left);
        viewModel.Editor.Roots[0].IsExpanded.ShouldBeFalse();
    });

    [Fact]
    public Task Expanding_a_group_of_thousands_of_tokens_realizes_only_the_rows_on_screen() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("big.tokens.json", BigFile(2500)));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);

        viewModel.Editor.Select("Big.t2000").ShouldBeTrue();
        Ui.Settle();

        var tree = window.Find<ListBox>("TokenTree");
        tree.GetRealizedContainers().Count().ShouldBeLessThan(100);
        tree.SelectedItem.ShouldBeSameAs(viewModel.Editor.SelectedNode);
        TreeNames(tree).ShouldContain("t2000");
    });

    [Fact]
    public Task Clicking_the_same_problem_again_after_moving_away_jumps_to_its_token_again() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("broken.tokens.json", Fixtures.Broken));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        var problems = window.Find<ListBox>("ProblemList");

        window.Click((Control)problems.GetRealizedContainers().First());
        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Broken");

        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        window.Click((Control)problems.GetRealizedContainers().First());

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Broken");
    });

    [Fact]
    public Task A_click_on_a_group_row_selects_and_toggles_it_and_a_double_click_toggles_it_once() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");

        window.Click(TreeLabel(tree, "Enemy"));

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy");
        viewModel.Editor.Roots[0].IsExpanded.ShouldBeTrue();

        window.Click(TreeLabel(tree, "Enemy"), offset: -20);
        viewModel.Editor.Roots[0].IsExpanded.ShouldBeFalse();

        window.DoubleClick(TreeLabel(tree, "color"));

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("color");
        viewModel.Editor.Roots[1].IsExpanded.ShouldBeTrue();
        viewModel.Editor.Roots[0].IsExpanded.ShouldBeFalse();
    });

    [Fact]
    public Task A_click_on_a_token_row_toggles_nothing_and_a_double_click_on_another_group_s_chevron_toggles_only_that_group() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");

        window.Click(TreeLabel(tree, "Speed"));
        viewModel.Editor.Roots[0].IsExpanded.ShouldBeTrue();

        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        window.DoubleClick(Chevron(tree, "color"));

        viewModel.Editor.Roots[0].IsExpanded.ShouldBeTrue();
        viewModel.Editor.Roots[1].IsExpanded.ShouldBeFalse();
    });

    [Fact]
    public Task A_double_click_on_the_tree_s_empty_area_toggles_nothing() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");
        var expanded = viewModel.Editor.Roots[0].IsExpanded;

        var bottom = tree.TranslatePoint(new Avalonia.Point(tree.Bounds.Width / 2, tree.Bounds.Height - 20), window).ShouldNotBeNull();
        window.MouseDown(bottom, MouseButton.Left);
        window.MouseUp(bottom, MouseButton.Left);
        window.MouseDown(bottom, MouseButton.Left);
        window.MouseUp(bottom, MouseButton.Left);
        Ui.Settle();

        viewModel.Editor.Roots[0].IsExpanded.ShouldBe(expanded);
    });

    [Fact]
    public Task Ctrl_click_on_the_selected_row_keeps_it_selected_in_the_tree() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Speed");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");
        var label = TreeLabel(tree, "Speed");

        var point = label.TranslatePoint(new Avalonia.Point(label.Bounds.Width / 2, label.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
        Ui.Settle();

        tree.SelectedItem.ShouldBeSameAs(viewModel.Editor.SelectedNode);
    });

    [Fact]
    public Task Collapsing_the_group_that_holds_the_selection_selects_the_group_and_keeps_the_keyboard_on_it() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Enemy.Spread");
        Ui.Settle();
        var tree = window.Find<ListBox>("TokenTree");
        tree.ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull().Focus();

        window.Click(Chevron(tree, "Enemy"));

        viewModel.Editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy");
        window.Find<SelectableTextBlock>("DetailsPath").Text.ShouldBe("Enemy");
        tree.SelectedItem.ShouldBeSameAs(viewModel.Editor.SelectedNode);
        tree.ContainerFromItem(viewModel.Editor.SelectedNode!).ShouldNotBeNull().IsKeyboardFocusWithin.ShouldBeTrue();
    });

    [Fact]
    public Task The_tree_keeps_its_scroll_position_through_an_edit() => Headless.Run(async () =>
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("big.tokens.json", BigFile(500)));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        viewModel.Editor.Select("Big.t300").ShouldBeTrue();
        Ui.Settle();
        var scroll = window.Find<ListBox>("TokenTree").GetVisualDescendants().OfType<ScrollViewer>().First();
        var before = scroll.Offset.Y;
        before.ShouldBeGreaterThan(1000);

        viewModel.Editor.EditValue("7").ShouldBeTrue();
        Ui.Settle();

        scroll.Offset.Y.ShouldBe(before, 40);
    });

    [Theory]
    [InlineData("light", "Icon.Moon")]
    [InlineData("dark", "Icon.Sun")]
    public Task The_theme_button_shows_the_theme_it_switches_to(string theme, string icon) => Headless.Run(() =>
    {
        var window = new MainWindow { DataContext = new MainViewModel(new FakeFileAccess()) };
        window.RequestedThemeVariant = theme == "dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        window.Show();
        Ui.Settle();

        window.Find<Icon>("ThemeIcon").Data.ShouldNotBeNull().ShouldBeSameAs(window.FindResource(icon));
    });

    internal static string BigFile(int count)
    {
        var json = new System.Text.StringBuilder("{ \"Big\": { \"$type\": \"number\"");
        for (var i = 0; i < count; i++)
        {
            json.Append(System.FormattableString.Invariant($", \"t{i}\": {{ \"$value\": {i} }}"));
        }

        return json.Append("} }").ToString();
    }

    internal static string[] TreeNames(ListBox tree) =>
        tree.GetRealizedContainers()
            .Where(item => item.IsEffectivelyVisible)
            .Select(item => ((TokenNodeViewModel)item.DataContext!).Name)
            .ToArray();

    internal static Control TreeLabel(ListBox tree, string name) =>
        tree.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "NodeName" && t.Text == name && t.IsEffectivelyVisible);

    private static Control Chevron(ListBox tree, string name) =>
        tree.GetRealizedContainers().First(c => ((TokenNodeViewModel)c.DataContext!).Name == name)
            .GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "Chevron");

    private static void Press(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Ui.Settle();
    }

    private static string[] Texts(Control control) =>
        control.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToArray();
}

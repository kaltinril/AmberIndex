using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The view takes the keyboard when it first shows and when a click lands where no control takes it, so shortcuts work
/// at once: a browser page sends keys to the editor only once a control in it has the keyboard (the browser head focuses
/// its page element each time the top level gets focus).
/// </summary>
public sealed class KeyboardFocusTests
{
    private static async Task<(MainWindow Window, int[] GotFocus)> OpenAsync()
    {
        var viewModel = new MainViewModel(new FakeFileAccess().Returns("game.tokens.json", Fixtures.Game));
        var window = Ui.ShowWindow(viewModel);
        await viewModel.Editor.OpenAsync(TestContext.Current.CancellationToken);
        Ui.Settle();
        var gotFocus = new int[1];
        window.GotFocus += (_, _) => gotFocus[0]++;
        return (window, gotFocus);
    }

    [Fact]
    public Task The_view_takes_the_keyboard_when_it_first_shows() => Headless.Run(() =>
    {
        var window = new MainWindow { DataContext = new MainViewModel(new FakeFileAccess()), Width = 1280, Height = 800 };
        var gotFocus = 0;
        window.GotFocus += (_, _) => gotFocus++;

        window.Show();
        Ui.Settle();

        window.FocusManager.ShouldNotBeNull().GetFocusedElement().ShouldBeSameAs(window.Find<Control>("KeyboardHome"));
        gotFocus.ShouldBe(1);
    });

    [Fact]
    public Task A_click_where_no_control_takes_it_gives_the_view_the_keyboard_when_nothing_has_it() => Headless.Run(async () =>
    {
        var (window, gotFocus) = await OpenAsync();
        window.FocusManager.ShouldNotBeNull().Focus(null);

        window.Click(window.Find<TextBlock>("StatusText"));

        window.FocusManager.GetFocusedElement().ShouldBeSameAs(window.Find<Control>("KeyboardHome"));
        gotFocus[0].ShouldBe(1);
    });

    [Fact]
    public Task A_click_where_no_control_takes_it_gives_the_keyboard_again_while_it_rests_so_a_browser_page_takes_it_back() => Headless.Run(async () =>
    {
        var (window, gotFocus) = await OpenAsync();

        window.Click(window.Find<TextBlock>("StatusText"));

        window.FocusManager.ShouldNotBeNull().GetFocusedElement().ShouldBeSameAs(window.Find<Control>("KeyboardHome"));
        gotFocus[0].ShouldBe(1);
    });

    [Fact]
    public Task A_click_where_no_control_takes_it_leaves_the_keyboard_in_a_text_box() => Headless.Run(async () =>
    {
        var (window, _) = await OpenAsync();
        var search = window.Find<TextBox>("SearchBox");
        search.Focus();

        window.Click(window.Find<TextBlock>("StatusText"));

        window.FocusManager.ShouldNotBeNull().GetFocusedElement().ShouldBeSameAs(search);
    });
}

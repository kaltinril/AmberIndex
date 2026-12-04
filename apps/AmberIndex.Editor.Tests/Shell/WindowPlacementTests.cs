using AmberIndex.Editor.Shell;
using Avalonia;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>A saved window position is restored only where a screen can show it.</summary>
public sealed class WindowPlacementTests
{
    private static readonly Size MinSize = new(900, 560);

    private static readonly ScreenArea Primary = new(new PixelRect(0, 0, 1920, 1040), Scaling: 1, IsPrimary: true);

    private static readonly ScreenArea LeftHiDpi = new(new PixelRect(-2560, 0, 2560, 1400), Scaling: 2, IsPrimary: false);

    [Fact]
    public void A_window_that_fits_its_screen_is_restored_as_saved()
    {
        var saved = new WindowPlacement(100, 80, 1280, 800, IsMaximized: false);

        WindowPlacement.Clamp(saved, [Primary], MinSize).ShouldBe(saved);
    }

    [Fact]
    public void A_window_on_a_screen_that_is_gone_moves_to_the_middle_of_the_primary_screen()
    {
        var saved = new WindowPlacement(-2000, 100, 1280, 800, IsMaximized: true);

        var restored = WindowPlacement.Clamp(saved, [Primary], MinSize);

        restored.ShouldBe(new WindowPlacement(320, 120, 1280, 800, IsMaximized: true));
    }

    [Fact]
    public void A_window_hanging_off_an_edge_is_pulled_back_onto_the_screen()
    {
        var restored = WindowPlacement.Clamp(new WindowPlacement(1500, 900, 1280, 800, IsMaximized: false), [Primary], MinSize);

        restored.ShouldBe(new WindowPlacement(640, 240, 1280, 800, IsMaximized: false));
    }

    [Fact]
    public void A_window_larger_than_its_screen_shrinks_to_fit_but_not_below_the_minimum()
    {
        var restored = WindowPlacement.Clamp(new WindowPlacement(0, 0, 4000, 3000, IsMaximized: false), [Primary], MinSize);
        restored.ShouldBe(new WindowPlacement(0, 0, 1920, 1040, IsMaximized: false));

        var tiny = new ScreenArea(new PixelRect(0, 0, 800, 500), 1, IsPrimary: true);
        var onTiny = WindowPlacement.Clamp(new WindowPlacement(0, 0, 1280, 800, IsMaximized: false), [tiny], MinSize);
        onTiny.Width.ShouldBe(900);
        onTiny.Height.ShouldBe(560);
        onTiny.X.ShouldBe(0);
        onTiny.Y.ShouldBe(0);
    }

    [Fact]
    public void A_window_stays_on_the_screen_that_shows_most_of_it_using_that_screen_s_scaling()
    {
        // 1000 by 600 DIPs is 2000 by 1200 pixels at 200 %: it fits the left screen where it was.
        var saved = new WindowPlacement(-2400, 100, 1000, 600, IsMaximized: false);

        WindowPlacement.Clamp(saved, [Primary, LeftHiDpi], MinSize).ShouldBe(saved);

        // Too wide for the left screen at 200 %: 1400 DIPs is clamped to its 1280.
        var wide = WindowPlacement.Clamp(new WindowPlacement(-2400, 100, 1400, 600, IsMaximized: false), [Primary, LeftHiDpi], MinSize);
        wide.ShouldBe(new WindowPlacement(-2560, 100, 1280, 600, IsMaximized: false));
    }

    [Fact]
    public void With_no_screens_reported_the_saved_size_is_kept()
    {
        var saved = new WindowPlacement(50, 60, 1280, 800, IsMaximized: false);

        WindowPlacement.Clamp(saved, [], MinSize).ShouldBe(saved);
    }
}

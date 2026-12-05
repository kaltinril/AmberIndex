namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using Avalonia;

/// <summary>
/// Where the desktop window was: its position in physical pixels (as <c>Window.Position</c>), its size in device
/// independent pixels (as <c>Window.Width</c> and <c>Height</c>) and whether it was maximized.
/// </summary>
/// <param name="X">The left edge, in pixels.</param>
/// <param name="Y">The top edge, in pixels.</param>
/// <param name="Width">The width, in device independent pixels.</param>
/// <param name="Height">The height, in device independent pixels.</param>
/// <param name="IsMaximized">Whether the window was maximized (the position and size are then its normal bounds).</param>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized)
{
    /// <summary>
    /// Moves a saved placement where a screen shows it whole: onto the screen that showed most of it (the primary screen,
    /// centered, when none does), no larger than that screen's working area and no smaller than the window's minimum.
    /// With no screens reported the placement is kept.
    /// </summary>
    public static WindowPlacement Clamp(WindowPlacement saved, IReadOnlyList<ScreenArea> screens, Size minimum)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(screens);
        if (screens.Count == 0)
        {
            return saved;
        }

        ScreenArea? target = null;
        long shown = 0;
        foreach (var screen in screens)
        {
            var area = Visible(saved, screen);
            if (area > shown)
            {
                shown = area;
                target = screen;
            }
        }

        var centered = target is null;
        target ??= FirstPrimary(screens);
        var work = target.WorkingArea;
        var scaling = target.Scaling > 0 ? target.Scaling : 1;
        var width = Math.Max(Math.Min(saved.Width, work.Width / scaling), minimum.Width);
        var height = Math.Max(Math.Min(saved.Height, work.Height / scaling), minimum.Height);
        var pixelWidth = (int)Math.Round(width * scaling);
        var pixelHeight = (int)Math.Round(height * scaling);
        var x = centered ? work.X + ((work.Width - pixelWidth) / 2) : saved.X;
        var y = centered ? work.Y + ((work.Height - pixelHeight) / 2) : saved.Y;

        // Within the working area; a window larger than the screen keeps its top left corner, and so its title bar, on it.
        x = Math.Max(Math.Min(x, work.Right - pixelWidth), work.X);
        y = Math.Max(Math.Min(y, work.Bottom - pixelHeight), work.Y);
        return new WindowPlacement(x, y, width, height, saved.IsMaximized);
    }

    private static long Visible(WindowPlacement placement, ScreenArea screen)
    {
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        var window = new PixelRect(placement.X, placement.Y, (int)Math.Round(placement.Width * scaling), (int)Math.Round(placement.Height * scaling));
        var overlap = window.Intersect(screen.WorkingArea);
        return overlap.Width <= 0 || overlap.Height <= 0 ? 0 : (long)overlap.Width * overlap.Height;
    }

    private static ScreenArea FirstPrimary(IReadOnlyList<ScreenArea> screens)
    {
        foreach (var screen in screens)
        {
            if (screen.IsPrimary)
            {
                return screen;
            }
        }

        return screens[0];
    }
}

/// <summary>A screen as <see cref="WindowPlacement.Clamp"/> sees it.</summary>
/// <param name="WorkingArea">The area windows may use (without task bars or docks), in pixels.</param>
/// <param name="Scaling">The screen's scale factor: pixels per device independent pixel.</param>
/// <param name="IsPrimary">Whether this is the primary screen.</param>
public sealed record ScreenArea(PixelRect WorkingArea, double Scaling, bool IsPrimary);

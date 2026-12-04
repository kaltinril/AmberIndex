namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

/// <summary>
/// Restores the desktop window where it was last closed, clamped to a screen that can show it
/// (<see cref="WindowPlacement.Clamp"/>), and saves its placement when it closes: its normal position and size, and
/// whether it was maximized.
/// </summary>
public static class WindowPlacementTracker
{
    /// <summary>Restores the saved placement (call before the window is shown) and saves the placement on close.</summary>
    public static void Attach(Window window, EditorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(settings);
        var normal = Restore(window, settings.Window);

        void Track()
        {
            if (window.WindowState == WindowState.Normal && window.IsVisible)
            {
                // The client size is what Width and Height set; it follows the user's resizing, which Width may not.
                var size = window.ClientSize;
                var width = size.Width > 0 ? size.Width : window.Width;
                var height = size.Height > 0 ? size.Height : window.Height;
                if (double.IsFinite(width) && double.IsFinite(height))
                {
                    normal = new WindowPlacement(window.Position.X, window.Position.Y, width, height, IsMaximized: false);
                }
            }
        }

        window.Opened += (_, _) => Track();
        window.PositionChanged += (_, _) => Track();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WidthProperty || e.Property == Window.HeightProperty || e.Property == Window.ClientSizeProperty)
            {
                Track();
            }
        };
        window.Closing += (_, _) => Track();
        window.Closed += (_, _) =>
        {
            if (normal is not null)
            {
                settings.Window = normal with { IsMaximized = window.WindowState == WindowState.Maximized };
                settings.Save();
            }
        };
    }

    private static WindowPlacement? Restore(Window window, WindowPlacement? saved)
    {
        if (saved is null)
        {
            return null;
        }

        var screens = new List<ScreenArea>();
        foreach (var screen in window.Screens.All)
        {
            screens.Add(new ScreenArea(screen.WorkingArea, screen.Scaling, screen.IsPrimary));
        }

        var placement = WindowPlacement.Clamp(saved, screens, new Size(window.MinWidth, window.MinHeight));
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = new PixelPoint(placement.X, placement.Y);
        window.Width = placement.Width;
        window.Height = placement.Height;
        if (placement.IsMaximized)
        {
            window.WindowState = WindowState.Maximized;
        }

        return placement with { IsMaximized = false };
    }
}

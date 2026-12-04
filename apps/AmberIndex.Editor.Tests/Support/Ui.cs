using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Shouldly;

namespace AmberIndex.Editor.Tests.Support;

/// <summary>Finds the editor's named controls and drives them with headless mouse and keyboard input.</summary>
internal static class Ui
{
    public static MainWindow ShowWindow(MainViewModel viewModel)
    {
        var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 800 };
        window.Show();
        Settle();
        return window;
    }

    public static T Find<T>(this Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<MainView>().Single().FindControl<T>(name).ShouldNotBeNull(name);

    /// <summary>Runs queued dispatcher work and lays the window out again, as the next frame would.</summary>
    public static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Clicks the middle of a control with the left mouse button, moved right by <paramref name="offset"/>: a click away
    /// from the last one is never taken as the second click of a double click, which headless clicks in a row would be.
    /// </summary>
    public static void Click(this Window window, Control control, double offset = 0)
    {
        control.IsEffectivelyVisible.ShouldBeTrue(control.Name);
        var point = control.TranslatePoint(new Point((control.Bounds.Width / 2) + offset, control.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle();
    }

    /// <summary>Double-clicks the middle of a control: two clicks in a row, which the second press reports as a double click.</summary>
    public static void DoubleClick(this Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle();
    }

    /// <summary>Counts the distinct colors in a region of a rendered frame.</summary>
    public static int DistinctColors(WriteableBitmap frame, int x, int y, int width, int height)
    {
        using var buffer = frame.Lock();
        var row = new int[width];
        var colors = new System.Collections.Generic.HashSet<int>();
        for (var line = y; line < y + height; line++)
        {
            Marshal.Copy(buffer.Address + (line * buffer.RowBytes) + (x * 4), row, 0, width);
            colors.UnionWith(row);
        }

        return colors.Count;
    }

    /// <summary>Replaces a text box's text by focusing it, selecting everything and typing.</summary>
    public static void Type(this Window window, TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        window.KeyRelease(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        window.KeyTextInput(text);
        Settle();
    }
}

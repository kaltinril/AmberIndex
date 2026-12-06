using System.Linq;
using AmberIndex.Editor.Shell;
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
    public static MainWindow ShowWindow(MainViewModel viewModel, EditorShell? shell = null, double width = 1280, double height = 800)
    {
        var window = new MainWindow { DataContext = viewModel, Width = width, Height = height };
        if (shell is not null)
        {
            EditorShell.SetShell(window, shell);
        }

        window.Show();
        Settle();
        return window;
    }

    /// <summary>A shell over in-memory settings, for the Windows shortcuts, with no recent files unless asked.</summary>
    public static EditorShell Shell(EditorSettings? settings = null, System.Func<string, System.Threading.Tasks.Task<bool>>? openRecent = null) =>
        new(settings ?? new EditorSettings(new InMemorySettingsStore()), ShortcutPlatform.Windows, openRecent, openRecent is null ? null : _ => true);

    /// <summary>
    /// Finds a named control of the editor: in MainView's own XAML, else anywhere inside it (the inspector, the add dialog
    /// and the tree rows are their own XAML).
    /// </summary>
    public static T Find<T>(this Window window, string name)
        where T : Control
    {
        var view = window.GetVisualDescendants().OfType<MainView>().Single();
        return view.FindControl<T>(name)
            ?? view.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
            ?? throw new ShouldAssertException("No " + typeof(T).Name + " named " + name + " in the view.");
    }

    /// <summary>Presses and releases a key with modifiers on the window, then settles.</summary>
    public static void PressKey(this Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Settle();
    }

    /// <summary>Drags from the middle of one control to the middle of another with the left button, in steps.</summary>
    public static void DragTo(this Window window, Control from, Control to, double dyOffset = 0)
    {
        var start = from.TranslatePoint(new Point(from.Bounds.Width / 2, from.Bounds.Height / 2), window).ShouldNotBeNull();
        var end = to.TranslatePoint(new Point(to.Bounds.Width / 2, (to.Bounds.Height / 2) + dyOffset), window).ShouldNotBeNull();
        window.MouseDown(start, MouseButton.Left);
        const int steps = 6;
        for (var i = 1; i <= steps; i++)
        {
            window.MouseMove(start + ((end - start) * i / steps), RawInputModifiers.LeftMouseButton);
            Settle();
        }

        window.MouseUp(end, MouseButton.Left);
        Settle();
    }

    /// <summary>Drags a control by an offset with the left button, in steps.</summary>
    public static void DragBy(this Window window, Control control, double dx, double dy)
    {
        var start = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseDown(start, MouseButton.Left);
        const int steps = 4;
        for (var i = 1; i <= steps; i++)
        {
            window.MouseMove(start + new Point(dx * i / steps, dy * i / steps), RawInputModifiers.LeftMouseButton);
            Settle();
        }

        window.MouseUp(start + new Point(dx, dy), MouseButton.Left);
        Settle();
    }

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
        // Laid out first: a click aims at where the control is drawn now, not where an earlier layout put it.
        Settle();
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

using System.Collections.Generic;
using System.Linq;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Shouldly;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>Shows a value editor or a number field in a headless window and drives it with mouse and keyboard input.</summary>
internal static class EditorHost
{
    public const string FocusTargetName = "FocusTarget";

    /// <summary>Shows <paramref name="content"/> above a spare text box that takes the focus away when asked.</summary>
    public static Window Show(Control content, double width = 560, double height = 900)
    {
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        panel.Children.Add(content);
        panel.Children.Add(new TextBox { Name = FocusTargetName });
        var window = new Window { Width = width, Height = height, Content = panel };
        window.Show();
        Ui.Settle();
        return window;
    }

    /// <summary>Finds the one descendant of <paramref name="root"/> with this name.</summary>
    public static T Part<T>(this Visual root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => c.Name == name).ToList() switch
        {
            [var only] => only,
            var found => throw new ShouldAssertException($"Expected one {typeof(T).Name} named {name}, found {found.Count}."),
        };

    /// <summary>Finds every descendant of <paramref name="root"/> with this name, in visual order.</summary>
    public static List<T> Parts<T>(this Visual root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => c.Name == name).ToList();

    public static void Press(this Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Ui.Settle();
    }

    /// <summary>Replaces the box's text and presses Enter.</summary>
    public static void Enter(this Window window, TextBox box, string text)
    {
        window.Type(box, text);
        window.Press(Key.Enter);
    }

    /// <summary>Moves the keyboard focus to the spare text box.</summary>
    public static void FocusElsewhere(this Window window)
    {
        window.Part<TextBox>(FocusTargetName).Focus();
        Ui.Settle();
    }

    /// <summary>Presses the left button on the middle of <paramref name="control"/> (plus an offset), moves by <paramref name="dx"/>, <paramref name="dy"/> in steps, and releases.</summary>
    public static void Drag(this Window window, Control control, double dx, double dy = 0, RawInputModifiers modifiers = RawInputModifiers.None, Point? from = null)
    {
        var start = control.TranslatePoint(from ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseDown(start, MouseButton.Left, modifiers);
        const int steps = 4;
        for (var i = 1; i <= steps; i++)
        {
            window.MouseMove(start + new Point(dx * i / steps, dy * i / steps), modifiers | RawInputModifiers.LeftMouseButton);
            Ui.Settle();
        }

        window.MouseUp(start + new Point(dx, dy), MouseButton.Left, modifiers);
        Ui.Settle();
    }

    /// <summary>Clicks <paramref name="control"/> at a point inside it.</summary>
    public static void ClickAt(this Window window, Control control, Point at)
    {
        var point = control.TranslatePoint(at, window).ShouldNotBeNull();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Ui.Settle();
    }

    public static void Wheel(this Window window, Control control, double delta)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window).ShouldNotBeNull();
        window.MouseWheel(point, new Vector(0, delta));
        Ui.Settle();
    }
}

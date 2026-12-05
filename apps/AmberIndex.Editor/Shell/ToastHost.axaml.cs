namespace AmberIndex.Editor.Shell;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

/// <summary>
/// Shows a <see cref="ToastQueue"/>'s toasts at the bottom right of whatever it is placed in (the last child of the
/// editor's root grid, spanning every row; it takes only the stack's room, so the rest of the view stays clickable).
/// The countdowns pause while the pointer or the keyboard is on the toasts.
/// </summary>
public sealed partial class ToastHost : UserControl
{
    private ToastQueue queue = new(DispatcherShellScheduler.Instance);
    private bool pointerOver;

    /// <summary>Creates the host over its own queue, timed on the UI thread.</summary>
    public ToastHost()
    {
        InitializeComponent();
        Stack.ItemsSource = queue.Items;
        Stack.PointerEntered += (_, _) => SetPointerOver(true);
        Stack.PointerExited += (_, _) => SetPointerOver(false);
        Stack.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty)
            {
                UpdatePause();
            }
        };
    }

    /// <summary>
    /// Gets or sets the queue shown; set it to share one queue with a view model, or to a queue over a fake scheduler in
    /// tests.
    /// </summary>
    public ToastQueue Queue
    {
        get => queue;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            queue = value;
            Stack.ItemsSource = value.Items;
            UpdatePause();
        }
    }

    /// <summary>Shows a toast (see <see cref="ToastQueue.Show"/>).</summary>
    public Toast Show(ToastKind kind, string message, string? actionText = null, Action? action = null) =>
        queue.Show(kind, message, actionText, action);

    private void SetPointerOver(bool over)
    {
        pointerOver = over;
        UpdatePause();
    }

    private void UpdatePause()
    {
        if (pointerOver || Stack.IsKeyboardFocusWithin)
        {
            queue.Pause();
        }
        else
        {
            queue.Resume();
        }
    }
}

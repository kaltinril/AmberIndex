namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>What a <see cref="NumberField"/> committed or previews.</summary>
public sealed class NumberFieldEventArgs(double value, bool isNone, string? suffix) : EventArgs
{
    /// <summary>Gets the number; 0 when <see cref="IsNone"/>.</summary>
    public double Value { get; } = value;

    /// <summary>Gets whether the field holds <c>none</c> (only when <see cref="NumberField.AllowNone"/>).</summary>
    public bool IsNone { get; } = isNone;

    /// <summary>Gets the suffix typed after the number, one of <see cref="NumberField.Suffixes"/> as listed there, or null.</summary>
    public string? Suffix { get; } = suffix;
}

/// <summary>
/// An inspector-style number box: type a number or arithmetic (<c>12*2</c>, <c>16+4</c>, invariant culture) and press
/// Enter or leave the box; Up and Down step by <see cref="Step"/>; the mouse wheel steps while the box has the focus;
/// dragging the handle at its left scrubs by <see cref="DragStep"/> per pixel. Shift makes a step or a scrub ten times
/// larger, Ctrl or Alt ten times finer. Values show as the shortest text that reads back as the same number.
/// </summary>
/// <remarks>
/// <see cref="ValueCommitted"/> is raised once per change the user makes (Enter, focus loss, a step, the end of a
/// drag), never when the value is unchanged; a drag raises <see cref="ValuePreview"/> as it moves. Setting
/// <see cref="Value"/> or <see cref="IsNone"/> never raises an event, and setting the value the field already holds
/// keeps what the user is typing. Typed text that is not a number or is outside <see cref="Minimum"/> to
/// <see cref="Maximum"/> commits nothing and sets <see cref="ValidationMessage"/>; Escape restores the value.
/// </remarks>
public sealed class NumberField : UserControl
{
    private const double DragThreshold = 3;

    private static readonly Geometry GripGeometry = StreamGeometry.Parse("M8 7l-5 5 5 5 M16 7l5 5-5 5");

    private readonly TextBlock labelText;
    private readonly TextBlock unitText;
    private readonly Icon grip;
    private double value;
    private bool isNone;
    private string? label;
    private string? accessibleName;
    private IList<string> suffixes = Array.Empty<string>();

    private IPointer? dragPointer;
    private bool dragging;
    private double lastX;
    private double pressX;
    private double dragStart;
    private double dragRaw;
    private double dragShown;

    /// <summary>Creates a field showing 0.</summary>
    public NumberField()
    {
        labelText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        grip = new Icon { Data = GripGeometry, Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
        var handleContent = new Panel();
        handleContent.Children.Add(labelText);
        handleContent.Children.Add(grip);
        Handle = new Border
        {
            Name = "ScrubHandle",
            Classes = { "ve-scrub" },
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
            Child = handleContent,
        };
        ToolTip.SetTip(Handle, "Drag left or right to change. Shift: ten times faster. Ctrl or Alt: ten times finer.");
        Handle.PointerPressed += OnHandlePressed;
        Handle.PointerMoved += OnHandleMoved;
        Handle.PointerReleased += OnHandleReleased;
        Handle.PointerCaptureLost += OnHandleCaptureLost;

        unitText = new TextBlock { Classes = { "ve-unit" }, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        TextBox = new TextBox
        {
            Name = "NumberBox",
            Classes = { "ve-number" },
            InnerLeftContent = Handle,
            InnerRightContent = unitText,
            Text = NumberText.Format(0),
        };
        ToolTip.SetTip(TextBox, HelpText);
        TextBox.AddHandler(KeyDownEvent, OnTextKeyDown, RoutingStrategies.Tunnel);
        TextBox.AddHandler(PointerWheelChangedEvent, OnTextWheel, RoutingStrategies.Tunnel);
        TextBox.LostFocus += (_, _) => CommitTypedText();
        Content = TextBox;
    }

    /// <summary>Raised when the user commits a changed value.</summary>
    public event EventHandler<NumberFieldEventArgs>? ValueCommitted;

    /// <summary>Raised while a drag moves the value, before the one commit at its end.</summary>
    public event EventHandler<NumberFieldEventArgs>? ValuePreview;

    /// <summary>Raised when <see cref="ValidationMessage"/> changes.</summary>
    public event EventHandler? ValidationChanged;

    /// <summary>Gets or sets the short label on the drag handle (<c>X</c>, <c>W</c>); null shows a drag grip instead.</summary>
    public string? Label
    {
        get => label;
        set
        {
            label = value;
            labelText.Text = value;
            labelText.IsVisible = !string.IsNullOrEmpty(value);
            grip.IsVisible = !labelText.IsVisible;
            UpdateAutomationName();
        }
    }

    /// <summary>Gets or sets a unit shown after the number, such as <c>%</c>; null shows none.</summary>
    public string? Unit
    {
        get => unitText.Text;
        set
        {
            unitText.Text = value;
            unitText.IsVisible = !string.IsNullOrEmpty(value);
        }
    }

    /// <summary>Gets or sets the box's name for screen readers; <see cref="Label"/> when null.</summary>
    public string? AccessibleName
    {
        get => accessibleName;
        set
        {
            accessibleName = value;
            UpdateAutomationName();
        }
    }

    /// <summary>Gets or sets the value; setting it shows it and raises no event.</summary>
    public double Value
    {
        get => value;
        set
        {
            if (!isNone && value.Equals(this.value))
            {
                return;
            }

            this.value = value;
            isNone = false;
            ShowValue();
        }
    }

    /// <summary>Gets or sets whether <c>none</c> and an empty box are accepted (a color component's <c>none</c>).</summary>
    public bool AllowNone
    {
        get;
        set
        {
            field = value;
            TextBox.PlaceholderText = value ? "none" : null;
        }
    }

    /// <summary>Gets or sets whether the field holds <c>none</c>; setting it raises no event.</summary>
    public bool IsNone
    {
        get => isNone;
        set
        {
            if (isNone == value)
            {
                return;
            }

            isNone = value;
            ShowValue();
        }
    }

    /// <summary>Gets or sets the smallest value; typed text below it is refused, steps and drags stop at it.</summary>
    public double Minimum { get; set; } = double.NegativeInfinity;

    /// <summary>Gets or sets the largest value; typed text above it is refused, steps and drags stop at it.</summary>
    public double Maximum { get; set; } = double.PositiveInfinity;

    /// <summary>Gets or sets what Up, Down and one wheel notch add or take away; 1 by default.</summary>
    public double Step { get; set; } = 1;

    /// <summary>Gets or sets how much one pixel of dragging changes the value; <see cref="Step"/> when null.</summary>
    public double? DragStep { get; set; }

    /// <summary>
    /// Gets or sets the suffixes the box accepts after a number, compared ignoring case (a dimension's <c>px</c> and
    /// <c>rem</c>); the one typed is reported in <see cref="NumberFieldEventArgs.Suffix"/> and not shown.
    /// </summary>
    public IList<string> Suffixes
    {
        get => suffixes;
        set => suffixes = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Gets whether the typed text is acceptable.</summary>
    public bool IsValid => ValidationMessage is null;

    /// <summary>Gets why the typed text was refused, or null.</summary>
    public string? ValidationMessage { get; private set; }

    /// <summary>Gets the text box.</summary>
    internal TextBox TextBox { get; }

    /// <summary>Gets the drag handle.</summary>
    internal Border Handle { get; }

    private static string HelpText => "Type a number or arithmetic such as 16*2, then Enter. Up and Down step; so does the mouse wheel while the box has the focus.";

    private static double Multiplier(KeyModifiers modifiers) =>
        (modifiers & KeyModifiers.Shift) != 0 ? 10
        : (modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0 ? 0.1
        : 1;

    private string ShownText => isNone ? string.Empty : NumberText.Format(value);

    private void UpdateAutomationName() => AutomationProperties.SetName(TextBox, accessibleName ?? label);

    private void ShowValue()
    {
        TextBox.Text = ShownText;
        SetValidation(null);
    }

    private void SetValidation(string? message)
    {
        if (message == ValidationMessage)
        {
            return;
        }

        ValidationMessage = message;
        TextBox.Classes.Set("invalid", message is not null);
        ToolTip.SetTip(TextBox, message ?? HelpText);
        ValidationChanged?.Invoke(this, EventArgs.Empty);
    }

    private double Clamp(double number) => Math.Clamp(number, Minimum, Maximum);

    private string? RangeProblem(double number)
    {
        if (number >= Minimum && number <= Maximum)
        {
            return null;
        }

        return double.IsFinite(Minimum) && double.IsFinite(Maximum)
            ? $"Must be from {NumberText.Format(Minimum)} to {NumberText.Format(Maximum)}."
            : double.IsFinite(Minimum) ? $"Must be at least {NumberText.Format(Minimum)}." : $"Must be at most {NumberText.Format(Maximum)}.";
    }

    // Reads the box: none, or a number (arithmetic allowed) with an optional suffix. Null message means success.
    private string? Parse(out double number, out bool none, out string? suffix)
    {
        number = 0;
        none = false;
        suffix = null;
        var text = (TextBox.Text ?? string.Empty).Trim();
        if (AllowNone && (text.Length == 0 || text.Equals("none", StringComparison.OrdinalIgnoreCase)))
        {
            none = true;
            return null;
        }

        foreach (var candidate in suffixes.OrderByDescending(s => s.Length))
        {
            if (text.Length > candidate.Length && text.EndsWith(candidate, StringComparison.OrdinalIgnoreCase))
            {
                suffix = candidate;
                text = text[..^candidate.Length].TrimEnd();
                break;
            }
        }

        return NumberExpression.TryEvaluate(text, out number, out var error) ? RangeProblem(number) : error;
    }

    private void CommitTypedText()
    {
        if (dragging || TextBox.Text == ShownText)
        {
            return;
        }

        var problem = Parse(out var number, out var none, out var suffix);
        if (problem is not null)
        {
            SetValidation(problem);
            return;
        }

        Commit(number, none, suffix);
    }

    private void Commit(double number, bool none, string? suffix)
    {
        var changed = none != isNone || (!none && !number.Equals(value)) || suffix is not null;
        value = none ? 0 : number;
        isNone = none;
        ShowValue();
        if (changed)
        {
            ValueCommitted?.Invoke(this, new NumberFieldEventArgs(value, isNone, suffix));
        }
    }

    private void StepBy(int direction, KeyModifiers modifiers)
    {
        var start = isNone ? 0 : value;
        if (TextBox.Text != ShownText && Parse(out var typed, out var none, out _) is null && !none)
        {
            start = typed;
        }

        var next = Clamp(NumberText.Step(start, Step * Multiplier(modifiers), direction));
        Commit(next, none: false, suffix: null);
    }

    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                CommitTypedText();
                TextBox.SelectAll();
                e.Handled = true;
                break;
            case Key.Escape when TextBox.Text != ShownText || !IsValid:
                ShowValue();
                TextBox.SelectAll();
                e.Handled = true;
                break;
            case Key.Up:
                StepBy(1, e.KeyModifiers);
                e.Handled = true;
                break;
            case Key.Down:
                StepBy(-1, e.KeyModifiers);
                e.Handled = true;
                break;
        }
    }

    private void OnTextWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!TextBox.IsKeyboardFocusWithin || e.Delta.Y == 0)
        {
            return;
        }

        StepBy(e.Delta.Y > 0 ? 1 : -1, e.KeyModifiers);
        e.Handled = true;
    }

    private void OnHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Handle).Properties.IsLeftButtonPressed)
        {
            return;
        }

        dragPointer = e.Pointer;
        e.Pointer.Capture(Handle);
        pressX = e.GetPosition(this).X;
        dragging = false;
        e.Handled = true;
    }

    private void OnHandleMoved(object? sender, PointerEventArgs e)
    {
        if (dragPointer != e.Pointer)
        {
            return;
        }

        var x = e.GetPosition(this).X;
        if (!dragging)
        {
            if (Math.Abs(x - pressX) < DragThreshold)
            {
                return;
            }

            if (TextBox.Text != ShownText)
            {
                CommitTypedText();
            }

            dragging = true;
            lastX = pressX;
            dragStart = isNone ? 0 : value;
            dragRaw = dragStart;
            dragShown = dragStart;
        }

        var increment = (DragStep ?? Step) * Multiplier(e.KeyModifiers);
        dragRaw = Clamp(dragRaw + ((x - lastX) * increment));
        lastX = x;
        var shown = Clamp(NumberText.Step(dragRaw, increment, 0));
        shown = Math.Round(shown, Math.Max(NumberText.Decimals(dragStart), NumberText.Decimals(increment)), MidpointRounding.AwayFromZero);
        if (!shown.Equals(dragShown))
        {
            dragShown = shown;
            TextBox.Text = NumberText.Format(shown);
            ValuePreview?.Invoke(this, new NumberFieldEventArgs(shown, false, null));
        }

        e.Handled = true;
    }

    private void OnHandleReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (dragPointer != e.Pointer)
        {
            return;
        }

        e.Pointer.Capture(null);
        EndDrag();
        e.Handled = true;
    }

    private void OnHandleCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndDrag();

    private void EndDrag()
    {
        if (dragPointer is null)
        {
            return;
        }

        dragPointer = null;
        if (!dragging)
        {
            TextBox.Focus();
            TextBox.SelectAll();
            return;
        }

        dragging = false;
        if (isNone || !dragShown.Equals(value))
        {
            Commit(dragShown, none: false, suffix: null);
        }
        else
        {
            ShowValue();
        }
    }
}

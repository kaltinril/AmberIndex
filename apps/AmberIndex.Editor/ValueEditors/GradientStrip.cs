namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

/// <summary>
/// A gradient's strip with a handle per stop. Click the strip to add a stop there (in the color the strip has there);
/// press a handle to select it and drag it along (rounded to 0.01, or 0.001 with Ctrl or Alt); with the strip focused,
/// Left and Right move the selected stop by 0.01 (Shift: 0.1) and Delete asks to remove it.
/// </summary>
public sealed class GradientStrip : ThemedControl
{
    private const double Pad = 10;
    private const double BarHeight = 28;
    private const double HandleSize = 14;
    private const double HandleTop = BarHeight + 7;

    private TokenGradient gradient = new(new TokenGradientStop(new TokenColor(TokenColorSpace.Srgb, 0, 0, 0), 0));
    private int selected;
    private int dragging = -1;
    private double grabOffset;
    private IPointer? pointer;
    private TokenGradient dragStart;

    /// <summary>Creates the strip.</summary>
    public GradientStrip()
    {
        Height = HandleTop + HandleSize + 4;
        Focusable = true;
        EditorUi.Describe(this, "Gradient stops: click the strip to add a stop, drag a stop to move it, Left and Right move the selected stop, Delete removes it");
    }

    /// <summary>Raised when another stop is selected.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised while a stop is dragged.</summary>
    public event EventHandler<TokenGradient>? Previewed;

    /// <summary>Raised once for a finished drag, an added stop or a key move.</summary>
    public event EventHandler<TokenGradient>? Committed;

    /// <summary>Raised when Delete is pressed with the strip focused.</summary>
    public event EventHandler? DeleteRequested;

    /// <summary>Gets or sets the gradient shown; setting it raises nothing and keeps the selection in range.</summary>
    public TokenGradient Gradient
    {
        get => gradient;
        set
        {
            gradient = value;
            selected = Math.Clamp(selected, 0, Math.Max(0, value.Stops.Count - 1));
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the selected stop's index in file order.</summary>
    public int SelectedIndex
    {
        get => selected;
        set
        {
            var next = Math.Clamp(value, 0, Math.Max(0, gradient.Stops.Count - 1));
            if (next != selected)
            {
                selected = next;
                InvalidateVisual();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private double TrackWidth => Math.Max(1, Bounds.Width - (2 * Pad));

    /// <summary>Returns the middle of stop <paramref name="index"/>'s handle.</summary>
    internal Point HandlePoint(int index) => new(Pad + (gradient.Stops[index].Position * TrackWidth), HandleTop + (HandleSize / 2));

    /// <summary>Returns the point on the strip at <paramref name="position"/> (0 to 1).</summary>
    internal Point PointAt(double position) => new(Pad + (position * TrackWidth), BarHeight / 2);

    /// <summary>Returns the color the gradient has at <paramref name="position"/>: between two stops of one space, each component and the alpha in proportion (a hue is the nearer stop's); otherwise the nearer stop's color.</summary>
    internal static TokenColor ColorAt(TokenGradient gradient, double position)
    {
        var stops = gradient.Stops.OrderBy(s => s.Position).ToList();
        if (position <= stops[0].Position)
        {
            return stops[0].Color;
        }

        if (position >= stops[^1].Position)
        {
            return stops[^1].Color;
        }

        var after = stops.FindIndex(s => s.Position > position);
        var (a, b) = (stops[after - 1], stops[after]);
        var t = (position - a.Position) / (b.Position - a.Position);
        var nearer = t < 0.5 ? a.Color : b.Color;
        if (a.Color.ColorSpace != b.Color.ColorSpace)
        {
            return nearer;
        }

        var meta = ColorSpaces.Components(a.Color.ColorSpace);
        double? Mix(int i)
        {
            var (from, to) = (a.Color.GetComponent(i), b.Color.GetComponent(i));
            return meta[i].IsHue || from is null || to is null ? nearer.GetComponent(i) : Math.Round(from.Value + ((to.Value - from.Value) * t), 4);
        }

        try
        {
            return new TokenColor(a.Color.ColorSpace, Mix(0), Mix(1), Mix(2), Math.Round(a.Color.Alpha + ((b.Color.Alpha - a.Color.Alpha) * t), 4));
        }
        catch (ArgumentException)
        {
            return nearer;
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var border = Brush("Amber.BorderStrong", Brushes.Gray);
        var accent = Brush("Amber.Accent", Brushes.Orange);
        var surface = Brush("Amber.Surface", Brushes.White);
        var bar = new Rect(Pad, 0, TrackWidth, BarHeight);
        var shape = new RoundedRect(bar, 6);
        using (context.PushClip(shape))
        {
            ColorSwatch.DrawCheckerboard(context, bar);
            var brush = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative) };
            foreach (var stop in gradient.Stops.OrderBy(s => s.Position))
            {
                brush.GradientStops.Add(new GradientStop(ColorEditor.ToAvalonia(stop.Color), stop.Position));
            }

            context.DrawRectangle(brush, null, bar);
        }

        context.DrawRectangle(null, new Pen(border, 1), shape.Deflate(0.5, 0.5));
        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            if (i != selected)
            {
                DrawHandle(context, i, border, surface, isSelected: false);
            }
        }

        if (gradient.Stops.Count > 0)
        {
            DrawHandle(context, selected, accent, surface, isSelected: true);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        var position = e.GetPosition(this);
        if (HandleAt(position) is { } handle)
        {
            SelectedIndex = handle;
            dragging = handle;
            dragStart = gradient;
            grabOffset = position.X - HandlePoint(handle).X;
            pointer = e.Pointer;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (position.Y <= BarHeight + 2)
        {
            AddStop(Math.Round(Math.Clamp((position.X - Pad) / TrackWidth, 0, 1), 2));
            e.Handled = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (dragging < 0 || e.Pointer != pointer)
        {
            Cursor = HandleAt(e.GetPosition(this)) is not null ? new Cursor(StandardCursorType.SizeWestEast) : null;
            return;
        }

        var fine = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;
        var position = Math.Round(Math.Clamp((e.GetPosition(this).X - grabOffset - Pad) / TrackWidth, 0, 1), fine ? 3 : 2);
        if (!position.Equals(gradient.Stops[dragging].Position))
        {
            gradient = Move(gradient, dragging, position);
            InvalidateVisual();
            Previewed?.Invoke(this, gradient);
        }

        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (dragging >= 0 && e.Pointer == pointer)
        {
            e.Pointer.Capture(null);
            EndDrag();
            e.Handled = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (gradient.Stops.Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left or Key.Right:
                var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.1 : 0.01;
                var position = Math.Clamp(NumberText.Step(gradient.Stops[selected].Position, step, e.Key == Key.Right ? 1 : -1), 0, 1);
                if (!position.Equals(gradient.Stops[selected].Position))
                {
                    gradient = Move(gradient, selected, position);
                    InvalidateVisual();
                    Committed?.Invoke(this, gradient);
                }

                e.Handled = true;
                break;
            case Key.Delete or Key.Back:
                DeleteRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
        }
    }

    private static TokenGradient Move(TokenGradient gradient, int index, double position)
    {
        var stops = gradient.Stops.ToList();
        stops[index] = new TokenGradientStop(stops[index].Color, position);
        return new TokenGradient(stops);
    }

    private void AddStop(double position)
    {
        var stops = gradient.Stops.ToList();
        var index = stops.FindIndex(s => s.Position > position);
        index = index < 0 ? stops.Count : index;
        stops.Insert(index, new TokenGradientStop(ColorAt(gradient, position), position));
        gradient = new TokenGradient(stops);
        selected = index;
        InvalidateVisual();

        // The commit comes first: a listener of SelectionChanged reads the new stop from the committed gradient.
        Committed?.Invoke(this, gradient);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EndDrag()
    {
        if (dragging < 0)
        {
            return;
        }

        dragging = -1;
        pointer = null;
        if (!gradient.Equals(dragStart))
        {
            Committed?.Invoke(this, gradient);
        }
    }

    private int? HandleAt(Point position)
    {
        int? best = null;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            var center = HandlePoint(i);
            var dx = Math.Abs(position.X - center.X);
            var dy = Math.Abs(position.Y - center.Y);
            if (dx <= (HandleSize / 2) + 3 && dy <= (HandleSize / 2) + 4 && (dx < bestDistance || i == selected))
            {
                best = i;
                bestDistance = i == selected ? -1 : dx;
            }
        }

        return best;
    }

    private void DrawHandle(DrawingContext context, int index, IBrush ring, IBrush surface, bool isSelected)
    {
        var center = HandlePoint(index);
        var tip = new StreamGeometry();
        using (var path = tip.Open())
        {
            path.BeginFigure(new Point(center.X, BarHeight + 1), true);
            path.LineTo(new Point(center.X - 5, HandleTop + 1));
            path.LineTo(new Point(center.X + 5, HandleTop + 1));
            path.EndFigure(true);
        }

        context.DrawGeometry(ring, null, tip);
        var box = new Rect(center.X - (HandleSize / 2), HandleTop, HandleSize, HandleSize);
        context.DrawRectangle(surface, new Pen(ring, isSelected ? 2.5 : 1.5), new RoundedRect(box.Inflate(1.5), 5));
        var color = ColorEditor.ToAvalonia(gradient.Stops[index].Color);
        using (context.PushClip(new RoundedRect(box.Deflate(1), 3)))
        {
            if (color.A < 255)
            {
                ColorSwatch.DrawCheckerboard(context, box);
            }

            context.DrawRectangle(new SolidColorBrush(color), null, box);
        }
    }
}

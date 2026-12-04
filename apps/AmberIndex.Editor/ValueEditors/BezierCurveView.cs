namespace AmberIndex.Editor.ValueEditors;

using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

/// <summary>
/// Draws a cubic Bezier timing curve from (0, 0) to (1, 1) with its two control points as handles to drag. x stays in
/// [0, 1], as the spec requires; y is free, and the view fits the handles each time a value is shown (not during a
/// drag, so the curve does not move under the pointer). A drag rounds to 0.01, or 0.001 with Ctrl or Alt.
/// </summary>
public sealed class BezierCurveView : ThemedControl
{
    private const double Pad = 14;
    private const double HandleRadius = 6;
    private const double GrabDistance = 12;

    private TokenCubicBezier curve = new(0, 0, 1, 1);
    private double viewMin = -0.2;
    private double viewMax = 1.2;
    private int dragging = -1;
    private int hover = -1;
    private Vector grabOffset;
    private IPointer? pointer;
    private TokenCubicBezier dragStart;

    /// <summary>Creates the view.</summary>
    public BezierCurveView()
    {
        Width = 168;
        Height = 196;
        ClipToBounds = true;
        EditorUi.Describe(this, "Timing curve: drag the two handles to shape it");
    }

    /// <summary>Raised while a handle moves.</summary>
    public event EventHandler<TokenCubicBezier>? Previewed;

    /// <summary>Raised once when a drag that moved a handle ends.</summary>
    public event EventHandler<TokenCubicBezier>? Committed;

    /// <summary>Gets or sets the curve shown; setting it raises nothing.</summary>
    public TokenCubicBezier Curve
    {
        get => curve;
        set
        {
            curve = value;
            if (dragging < 0)
            {
                viewMin = Math.Min(-0.2, Math.Min(value.Y1, value.Y2) - 0.1);
                viewMax = Math.Max(1.2, Math.Max(value.Y1, value.Y2) + 0.1);
            }

            InvalidateVisual();
        }
    }

    private Rect Plot => new(Pad, Pad, Math.Max(1, Bounds.Width - (2 * Pad)), Math.Max(1, Bounds.Height - (2 * Pad)));

    /// <summary>Returns where handle 0 (P1) or 1 (P2) is drawn, in the view's coordinates.</summary>
    public Point HandlePoint(int handle) => handle == 0 ? ToScreen(curve.X1, curve.Y1) : ToScreen(curve.X2, curve.Y2);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var background = Brush("Amber.SurfaceSubtle", Brushes.White);
        var border = Brush("Amber.Border", Brushes.LightGray);
        var muted = Brush("Amber.TextMuted", Brushes.Gray);
        var accent = Brush("Amber.Accent", Brushes.Orange);
        var surface = Brush("Amber.Surface", Brushes.White);

        context.DrawRectangle(background, new Pen(border, 1), new RoundedRect(new Rect(Bounds.Size).Deflate(0.5), 8));
        var start = ToScreen(0, 0);
        var end = ToScreen(1, 1);
        var gridPen = new Pen(border, 1, new DashStyle([3, 3], 0));
        context.DrawLine(gridPen, new Point(start.X, start.Y), new Point(end.X, start.Y));
        context.DrawLine(gridPen, new Point(start.X, end.Y), new Point(end.X, end.Y));
        context.DrawLine(new Pen(border, 1), start, end);

        var p1 = HandlePoint(0);
        var p2 = HandlePoint(1);
        var armPen = new Pen(muted, 1.25);
        context.DrawLine(armPen, start, p1);
        context.DrawLine(armPen, end, p2);

        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(start, false);
            path.CubicBezierTo(p1, p2, end);
            path.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(accent, 2.5, lineCap: PenLineCap.Round), geometry);
        context.DrawEllipse(muted, null, start, 3, 3);
        context.DrawEllipse(muted, null, end, 3, 3);
        for (var i = 0; i < 2; i++)
        {
            var active = i == dragging || (dragging < 0 && i == hover);
            context.DrawEllipse(active ? accent : surface, new Pen(accent, 2), i == 0 ? p1 : p2, HandleRadius, HandleRadius);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || HandleAt(e.GetPosition(this)) is not { } handle)
        {
            return;
        }

        dragging = handle;
        dragStart = curve;
        grabOffset = e.GetPosition(this) - HandlePoint(handle);
        pointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (dragging < 0 || e.Pointer != pointer)
        {
            var near = HandleAt(position) ?? -1;
            if (near != hover)
            {
                hover = near;
                Cursor = near >= 0 ? new Cursor(StandardCursorType.Hand) : null;
                InvalidateVisual();
            }

            return;
        }

        var fine = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;
        var (x, y) = FromScreen(position - grabOffset);
        var decimals = fine ? 3 : 2;
        x = Math.Round(Math.Clamp(x, 0, 1), decimals);
        y = Math.Round(Math.Clamp(y, viewMin, viewMax), decimals);
        var next = dragging == 0 ? new TokenCubicBezier(x, y, curve.X2, curve.Y2) : new TokenCubicBezier(curve.X1, curve.Y1, x, y);
        if (!next.Equals(curve))
        {
            curve = next;
            InvalidateVisual();
            Previewed?.Invoke(this, next);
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

    private void EndDrag()
    {
        if (dragging < 0)
        {
            return;
        }

        dragging = -1;
        pointer = null;
        InvalidateVisual();
        if (!curve.Equals(dragStart))
        {
            Committed?.Invoke(this, curve);
        }
    }

    private int? HandleAt(Point position)
    {
        var d1 = Distance(position, HandlePoint(0));
        var d2 = Distance(position, HandlePoint(1));
        var nearest = d2 < d1 ? 1 : 0;
        return Math.Min(d1, d2) <= GrabDistance ? nearest : null;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private Point ToScreen(double x, double y)
    {
        var plot = Plot;
        return new Point(plot.Left + (x * plot.Width), plot.Bottom - ((y - viewMin) / (viewMax - viewMin) * plot.Height));
    }

    private (double X, double Y) FromScreen(Point point)
    {
        var plot = Plot;
        return ((point.X - plot.Left) / plot.Width, viewMin + ((plot.Bottom - point.Y) / plot.Height * (viewMax - viewMin)));
    }
}

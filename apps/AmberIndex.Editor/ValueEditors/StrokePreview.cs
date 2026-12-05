namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Linq;
using Avalonia;
using Avalonia.Media;

/// <summary>Draws a short line in a stroke style: the keyword's look, or the dash pattern with its line cap (a rem as 16 px).</summary>
public sealed class StrokePreview : ThemedControl
{
    private const double Thickness = 3;
    private const double RemPixels = 16;

    private TokenStrokeStyle style = new(TokenStrokeStyleKeyword.Solid);

    /// <summary>Creates the preview.</summary>
    public StrokePreview()
    {
        Height = 30;
        MinWidth = 64;
    }

    /// <summary>Gets or sets the style drawn.</summary>
    public TokenStrokeStyle Style
    {
        get => style;
        set
        {
            style = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets a width to draw instead of 3 px, such as a border's.</summary>
    public double? StrokeThickness
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Returns the dash pattern and line cap that draw <paramref name="style"/> with a pen of <paramref name="thickness"/>
    /// (Avalonia's dashes count in pen widths): the dash array and its cap, or the look of <c>dashed</c> and <c>dotted</c>;
    /// no dashes for the other keywords.
    /// </summary>
    internal static (DashStyle? Dash, PenLineCap Cap) DashOf(TokenStrokeStyle style, double thickness)
    {
        switch (style.Keyword)
        {
            case null:
                var dashes = style.DashArray.Select(d => Math.Max(0, d.Unit == TokenDimensionUnit.Rem ? d.Value * RemPixels : d.Value) / thickness).ToArray();
                var cap = style.LineCap switch { TokenLineCap.Round => PenLineCap.Round, TokenLineCap.Square => PenLineCap.Square, _ => PenLineCap.Flat };
                var pattern = dashes.Length % 2 == 1 ? [.. dashes, .. dashes] : dashes;
                return (pattern.Any(d => d > 0) ? new DashStyle(pattern, 0) : null, cap);
            case TokenStrokeStyleKeyword.Dashed:
                return (new DashStyle([3, 2], 0), PenLineCap.Flat);
            case TokenStrokeStyleKeyword.Dotted:
                return (new DashStyle([0, 2], 0), PenLineCap.Round);
            default:
                return (null, PenLineCap.Flat);
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var ink = Brush("Amber.TextPrimary", Brushes.Black);
        var light = Brush("Amber.BorderStrong", Brushes.LightGray);
        var thickness = Math.Clamp(StrokeThickness ?? Thickness, 1, 10);
        var y = Math.Round(Bounds.Height / 2) + 0.5;
        var from = new Point(8, y);
        var to = new Point(Math.Max(9, Bounds.Width - 8), y);
        switch (style.Keyword)
        {
            case null or TokenStrokeStyleKeyword.Dashed or TokenStrokeStyleKeyword.Dotted:
                var (dash, cap) = DashOf(style, thickness);
                context.DrawLine(new Pen(ink, thickness, dash, cap), from, to);
                break;
            case TokenStrokeStyleKeyword.Double:
                var half = Math.Max(1, thickness / 2);
                context.DrawLine(new Pen(ink, half), from - new Point(0, thickness), to - new Point(0, thickness));
                context.DrawLine(new Pen(ink, half), from + new Point(0, thickness), to + new Point(0, thickness));
                break;
            case TokenStrokeStyleKeyword.Groove or TokenStrokeStyleKeyword.Ridge or TokenStrokeStyleKeyword.Inset or TokenStrokeStyleKeyword.Outset:
                var darkFirst = style.Keyword is TokenStrokeStyleKeyword.Groove or TokenStrokeStyleKeyword.Inset;
                var band = Math.Max(1.5, thickness / 2 + 0.5);
                context.DrawLine(new Pen(darkFirst ? ink : light, band), from - new Point(0, band / 2), to - new Point(0, band / 2));
                context.DrawLine(new Pen(darkFirst ? light : ink, band), from + new Point(0, band / 2), to + new Point(0, band / 2));
                break;
            default:
                context.DrawLine(new Pen(ink, thickness), from, to);
                break;
        }
    }
}

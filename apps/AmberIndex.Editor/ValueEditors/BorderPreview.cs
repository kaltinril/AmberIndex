namespace AmberIndex.Editor.ValueEditors;

using System;
using Avalonia;
using Avalonia.Media;

/// <summary>Draws a rounded box outlined with a border value: its color (as sRGB), width (a rem as 16 px) and style.</summary>
public sealed class BorderPreview : ThemedControl
{
    private const double RemPixels = 16;

    private TokenBorder border;

    /// <summary>Creates the preview.</summary>
    public BorderPreview()
    {
        Width = 96;
        Height = 72;
    }

    /// <summary>Gets or sets the border drawn.</summary>
    public TokenBorder Border
    {
        get => border;
        set
        {
            border = value;
            InvalidateVisual();
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var width = Math.Clamp(border.Width.Unit == TokenDimensionUnit.Rem ? border.Width.Value * RemPixels : border.Width.Value, 0, 16);
        var box = new Rect(Bounds.Size).Deflate(12 + (width / 2));
        context.DrawRectangle(Brush("Amber.Surface", Brushes.White), null, new RoundedRect(box, 8));
        if (width <= 0 || box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        var brush = new SolidColorBrush(ColorEditor.ToAvalonia(border.Color));
        if (border.Style.Keyword == TokenStrokeStyleKeyword.Double && width >= 3)
        {
            var line = width / 3;
            context.DrawRectangle(null, new Pen(brush, line), new RoundedRect(box.Inflate(line), 8 + line));
            context.DrawRectangle(null, new Pen(brush, line), new RoundedRect(box.Deflate(line), Math.Max(0, 8 - line)));
            return;
        }

        var (dash, cap) = StrokePreview.DashOf(border.Style, width);
        context.DrawRectangle(null, new Pen(brush, width, dash, cap), new RoundedRect(box, 8));
    }
}

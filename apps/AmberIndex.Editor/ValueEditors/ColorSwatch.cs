namespace AmberIndex.Editor.ValueEditors;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

/// <summary>
/// A color sample with rounded corners and a thin outline; a checkerboard shows through a color that is not opaque, so
/// transparency is visible in both themes.
/// </summary>
public sealed class ColorSwatch : Control
{
    /// <summary>Defines the <see cref="Color"/> property.</summary>
    public static readonly StyledProperty<Color> ColorProperty = AvaloniaProperty.Register<ColorSwatch, Color>(nameof(Color), Colors.Transparent);

    /// <summary>Defines the <see cref="CornerRadius"/> property.</summary>
    public static readonly StyledProperty<double> CornerRadiusProperty = AvaloniaProperty.Register<ColorSwatch, double>(nameof(CornerRadius), 6);

    /// <summary>Defines the <see cref="BorderBrush"/> property: the outline, the theme's swatch border by default.</summary>
    public static readonly StyledProperty<IBrush?> BorderBrushProperty = AvaloniaProperty.Register<ColorSwatch, IBrush?>(nameof(BorderBrush));

    private const double Cell = 5;
    private static readonly IBrush LightCell = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly IBrush DarkCell = new ImmutableSolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC));

    static ColorSwatch()
    {
        AffectsRender<ColorSwatch>(ColorProperty, CornerRadiusProperty, BorderBrushProperty);
    }

    /// <summary>Gets or sets the color shown.</summary>
    public Color Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>Gets or sets the corner radius.</summary>
    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>Gets or sets the outline brush.</summary>
    public IBrush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var shape = new RoundedRect(bounds, Math.Min(CornerRadius, Math.Min(bounds.Width, bounds.Height) / 2));
        using (context.PushClip(shape))
        {
            if (Color.A < 255)
            {
                DrawCheckerboard(context, bounds);
            }

            context.DrawRectangle(new SolidColorBrush(Color), null, bounds);
        }

        if (BorderBrush is { } outline)
        {
            context.DrawRectangle(null, new Pen(outline, 1), shape.Deflate(0.5, 0.5));
        }
    }

    /// <summary>Fills <paramref name="area"/> with the transparency checkerboard.</summary>
    internal static void DrawCheckerboard(DrawingContext context, Rect area)
    {
        context.DrawRectangle(LightCell, null, area);
        for (var y = 0; area.Top + (y * Cell) < area.Bottom; y++)
        {
            for (var x = y % 2; area.Left + (x * Cell) < area.Right; x += 2)
            {
                var cell = new Rect(area.Left + (x * Cell), area.Top + (y * Cell), Cell, Cell).Intersect(area);
                context.DrawRectangle(DarkCell, null, cell);
            }
        }
    }
}

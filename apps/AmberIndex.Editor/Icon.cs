namespace AmberIndex.Editor;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

/// <summary>
/// A line icon: a geometry drawn on a 24 by 24 grid, stroked with round ends in the inherited text color, so a
/// button's icon follows its text through hover, pressed, disabled and theme changes.
/// </summary>
public sealed class Icon : Control
{
    private const double GridSize = 24;

    // Rebuilt only when the brush or the thickness changes, not on every render.
    private Pen? pen;

    /// <summary>Defines the <see cref="Data"/> property.</summary>
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    /// <summary>Defines the <see cref="Foreground"/> property: the inherited text color.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    /// <summary>Defines the <see cref="StrokeThickness"/> property, in grid units.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty = AvaloniaProperty.Register<Icon, double>(nameof(StrokeThickness), 2);

    static Icon()
    {
        AffectsRender<Icon>(DataProperty, ForegroundProperty, StrokeThicknessProperty);
        WidthProperty.OverrideDefaultValue<Icon>(16);
        HeightProperty.OverrideDefaultValue<Icon>(16);
    }

    /// <summary>Gets or sets the icon's geometry, on a 24 by 24 grid.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Gets or sets the stroke color; inherited from the text color by default.</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Gets or sets the stroke thickness, in grid units.</summary>
    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty || change.Property == StrokeThicknessProperty)
        {
            pen = null;
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        if (Data is not { } data || Foreground is not { } brush)
        {
            return;
        }

        var size = Bounds.Size;
        var scale = System.Math.Min(size.Width, size.Height) / GridSize;
        var offset = new Vector((size.Width - (GridSize * scale)) / 2, (size.Height - (GridSize * scale)) / 2);
        pen ??= new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset)))
        {
            context.DrawGeometry(null, pen, data);
        }
    }
}

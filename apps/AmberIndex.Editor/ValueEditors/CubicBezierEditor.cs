namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// The <c>cubicBezier</c> editor: the curve with two draggable handles, the CSS presets (linear, ease, ease-in, ease-out,
/// ease-in-out) and the four coordinates in number fields. P1x and P2x stay in [0, 1], as spec 8.6 requires.
/// </summary>
public sealed class CubicBezierEditor : ValueEditor<TokenCubicBezier>
{
    /// <summary>The CSS easing keywords' curves, which the preset box offers.</summary>
    internal static readonly (string Name, TokenCubicBezier Curve)[] Presets =
    [
        ("Linear", new TokenCubicBezier(0, 0, 1, 1)),
        ("Ease", new TokenCubicBezier(0.25, 0.1, 0.25, 1)),
        ("Ease in", new TokenCubicBezier(0.42, 0, 1, 1)),
        ("Ease out", new TokenCubicBezier(0, 0, 0.58, 1)),
        ("Ease in out", new TokenCubicBezier(0.42, 0, 0.58, 1)),
    ];

    private readonly BezierCurveView view;
    private readonly ComboBox presets;
    private readonly NumberField x1;
    private readonly NumberField y1;
    private readonly NumberField x2;
    private readonly NumberField y2;
    private bool showing;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public CubicBezierEditor(TokenCubicBezier value)
        : base(value)
    {
        view = new BezierCurveView { Name = "CurveView" };
        view.Previewed += (_, curve) =>
        {
            ShowFields(curve);
            RaisePreview(curve);
        };
        view.Committed += (_, curve) => Commit(curve);

        presets = EditorUi.Combo("PresetBox", "Easing preset", Presets.Select(p => p.Name));
        presets.PlaceholderText = "Custom curve";
        presets.SelectionChanged += (_, _) =>
        {
            if (!showing && presets.SelectedIndex >= 0)
            {
                Commit(Presets[presets.SelectedIndex].Curve);
            }
        };

        x1 = Coordinate("X1Field", "X1", "First handle x", isX: true);
        y1 = Coordinate("Y1Field", "Y1", "First handle y", isX: false);
        x2 = Coordinate("X2Field", "X2", "Second handle x", isX: true);
        y2 = Coordinate("Y2Field", "Y2", "Second handle y", isX: false);
        var fields = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        fields.ColumnDefinitions.Add(new ColumnDefinition(EditorUi.Star));
        fields.ColumnDefinitions.Add(new ColumnDefinition(EditorUi.Star));
        fields.RowDefinitions.Add(new RowDefinition(EditorUi.Auto));
        fields.RowDefinitions.Add(new RowDefinition(EditorUi.Auto));
        Place(fields, x1, 0, 0);
        Place(fields, y1, 0, 1);
        Place(fields, x2, 1, 0);
        Place(fields, y2, 1, 1);

        var side = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        side.Children.Add(presets);
        side.Children.Add(fields);
        side.Children.Add(new TextBlock { Classes = { "ve-hint" }, Text = "Drag a handle on the curve; hold Ctrl or Alt for finer steps. x stays from 0 to 1." });
        Body = EditorUi.Row((view, EditorUi.Auto), (side, EditorUi.Star));
        FormMaxWidth = 460;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "cubicBezier";

    private static void Place(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private NumberField Coordinate(string name, string label, string accessibleName, bool isX)
    {
        var field = Track(new NumberField
        {
            Name = name,
            Label = label,
            AccessibleName = accessibleName,
            Minimum = isX ? 0 : double.NegativeInfinity,
            Maximum = isX ? 1 : double.PositiveInfinity,
            Step = 0.01,
            DragStep = 0.005,
        });
        field.ValueCommitted += (_, e) => TryCommit(() => With(name, e.Value));
        field.ValuePreview += (_, e) => TryPreview(() =>
        {
            var curve = With(name, e.Value);
            view.Curve = curve;
            return curve;
        });
        return field;
    }

    private TokenCubicBezier With(string field, double value)
    {
        var c = TypedValue;
        return field switch
        {
            "X1Field" => new TokenCubicBezier(value, c.Y1, c.X2, c.Y2),
            "Y1Field" => new TokenCubicBezier(c.X1, value, c.X2, c.Y2),
            "X2Field" => new TokenCubicBezier(c.X1, c.Y1, value, c.Y2),
            _ => new TokenCubicBezier(c.X1, c.Y1, c.X2, value),
        };
    }

    private void ShowFields(TokenCubicBezier value)
    {
        x1.Value = value.X1;
        y1.Value = value.Y1;
        x2.Value = value.X2;
        y2.Value = value.Y2;
    }

    private protected override void Show(TokenCubicBezier value)
    {
        showing = true;
        view.Curve = value;
        ShowFields(value);
        presets.SelectedIndex = Array.FindIndex(Presets, p => p.Curve.Equals(value));
        showing = false;
    }
}

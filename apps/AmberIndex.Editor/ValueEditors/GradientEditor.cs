namespace AmberIndex.Editor.ValueEditors;

using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// The <c>gradient</c> editor (spec 9.7): a strip with a handle per stop (click to add, drag to move, Delete to
/// remove), and the selected stop's position and color below it. Stops keep their file order; the strip draws them by
/// position.
/// </summary>
public sealed class GradientEditor : ValueEditor<TokenGradient>
{
    private readonly GradientStrip strip;
    private readonly TextBlock stopTitle;
    private readonly NumberField position;
    private readonly ColorEditor color;
    private readonly Button delete;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public GradientEditor(TokenGradient value)
        : base(value)
    {
        strip = new GradientStrip { Name = "GradientStrip" };

        stopTitle = EditorUi.Heading("STOP");
        stopTitle.VerticalAlignment = VerticalAlignment.Center;
        delete = EditorUi.TextButton("DeleteStopButton", EditorUi.DeleteIcon, "Delete stop", "Delete the selected stop (Delete key on the strip)");
        delete.Click += (_, _) => DeleteSelected();
        position = Track(new NumberField { Name = "PositionField", Label = "Pos", AccessibleName = "Stop position, from 0 to 1", Minimum = 0, Maximum = 1, Step = 0.01, DragStep = 0.005 });
        position.ValueCommitted += (_, e) => TryCommit(() => WithStop(new TokenGradientStop(Selected.Color, e.Value)));
        position.ValuePreview += (_, e) => TryPreview(() =>
        {
            var g = WithStop(new TokenGradientStop(Selected.Color, e.Value));
            strip.Gradient = g;
            return g;
        });
        color = Track(new ColorEditor(value.Stops[0].Color) { Name = "StopColorEditor", IsCompact = true });
        color.ValueCommitted += (_, e) => TryCommit(() => WithStop(new TokenGradientStop((TokenColor)e.Value, Selected.Position)));
        color.ValuePreview += (_, e) => TryPreview(() =>
        {
            var g = WithStop(new TokenGradientStop((TokenColor)e.Value, Selected.Position));
            strip.Gradient = g;
            return g;
        });

        strip.SelectionChanged += (_, _) => ShowSelected(TypedValue);
        strip.Previewed += (_, g) =>
        {
            position.Value = g.Stops[strip.SelectedIndex].Position;
            RaisePreview(g);
        };
        strip.Committed += (_, g) => Commit(g);
        strip.DeleteRequested += (_, _) => DeleteSelected();

        var grid = new PropertyGrid(64);
        grid.Add("Position", position).HorizontalAlignment = HorizontalAlignment.Left;
        position.Width = 140;
        grid.Add("Color", color);
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(EditorUi.Row((stopTitle, EditorUi.Star), (delete, EditorUi.Auto)));
        stack.Children.Add(grid);
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(strip);
        panel.Children.Add(new Border { Classes = { "ve-group" }, Child = stack });
        panel.Children.Add(new TextBlock { Classes = { "ve-hint" }, Text = "Click the strip to add a stop; drag a stop to move it; Delete removes the selected stop." });
        Body = panel;
        FormMaxWidth = 520;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "gradient";

    private TokenGradientStop Selected => TypedValue.Stops[strip.SelectedIndex];

    private protected override void Show(TokenGradient value)
    {
        strip.Gradient = value;
        ShowSelected(value);
    }

    private void ShowSelected(TokenGradient value)
    {
        var index = strip.SelectedIndex;
        var stop = value.Stops[index];
        stopTitle.Text = $"STOP {index + 1} OF {value.Stops.Count}";
        position.Value = stop.Position;
        color.Value = stop.Color;
        delete.IsEnabled = value.Stops.Count > 1;
    }

    private TokenGradient WithStop(TokenGradientStop stop)
    {
        var stops = TypedValue.Stops.ToList();
        stops[strip.SelectedIndex] = stop;
        return new TokenGradient(stops);
    }

    private void DeleteSelected()
    {
        if (TypedValue.Stops.Count < 2)
        {
            return;
        }

        var stops = TypedValue.Stops.ToList();
        stops.RemoveAt(strip.SelectedIndex);
        TryCommit(() => new TokenGradient(stops));
    }
}

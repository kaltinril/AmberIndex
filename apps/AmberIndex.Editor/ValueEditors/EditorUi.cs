namespace AmberIndex.Editor.ValueEditors;

using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>The value editors' shared building blocks: icon buttons, unit boxes, labels and label-and-field grids.</summary>
internal static class EditorUi
{
    public static readonly Geometry UpIcon = StreamGeometry.Parse("M6 15l6-6 6 6");
    public static readonly Geometry DownIcon = StreamGeometry.Parse("M6 9l6 6 6-6");
    public static readonly Geometry RemoveIcon = StreamGeometry.Parse("M7 7l10 10 M17 7l-10 10");
    public static readonly Geometry PlusIcon = StreamGeometry.Parse("M12 5v14 M5 12h14");
    public static readonly Geometry DeleteIcon = StreamGeometry.Parse("M4 7h16 M10 11v6 M14 11v6 M6 7l1 12a2 2 0 0 0 2 2h6a2 2 0 0 0 2-2l1-12 M9 7V4h6v3");

    /// <summary>Creates a small square button holding a line icon, named for screen readers and with a tooltip.</summary>
    public static Button IconButton(string name, Geometry icon, string label)
    {
        var button = new Button
        {
            Name = name,
            Classes = { "ve-icon" },
            Content = new Icon { Data = icon, Width = 14, Height = 14 },
        };
        Describe(button, label);
        return button;
    }

    /// <summary>Creates a button with an icon and text.</summary>
    public static Button TextButton(string name, Geometry icon, string text, string? tip = null)
    {
        var content = new StackPanel();
        content.Children.Add(new Icon { Data = icon, Width = 14, Height = 14 });
        content.Children.Add(new TextBlock { Text = text });
        var button = new Button { Name = name, Classes = { "ve-small" }, Content = content };
        AutomationProperties.SetName(button, text);
        ToolTip.SetTip(button, tip ?? text);
        return button;
    }

    /// <summary>Sets the screen reader name and the tooltip of a control.</summary>
    public static void Describe(Control control, string label)
    {
        AutomationProperties.SetName(control, label);
        ToolTip.SetTip(control, label);
    }

    /// <summary>Creates a drop-down of plain text items, named for screen readers.</summary>
    public static ComboBox Combo(string name, string label, IEnumerable<string> items)
    {
        var combo = new ComboBox { Name = name, Classes = { "ve-combo" }, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var item in items)
        {
            combo.Items.Add(new ComboBoxItem { Content = item });
        }

        Describe(combo, label);
        return combo;
    }

    /// <summary>Creates a field caption.</summary>
    public static TextBlock Caption(string text) => new() { Text = text, Classes = { "ve-label" }, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Creates a section heading inside a composite editor.</summary>
    public static TextBlock Heading(string text) => new() { Text = text, Classes = { "ve-heading" } };

    /// <summary>Lays controls out in one row: each column sized by its <see cref="GridLength"/>, 6 apart.</summary>
    public static Grid Row(params (Control Control, GridLength Width)[] cells)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        for (var i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(cells[i].Width));
            Grid.SetColumn(cells[i].Control, i);
            grid.Children.Add(cells[i].Control);
        }

        return grid;
    }

    public static GridLength Star => new(1, GridUnitType.Star);

    public static GridLength Auto => GridLength.Auto;

    public static GridLength Pixels(double width) => new(width);
}

/// <summary>A two-column form: a caption on the left, its editor on the right, one row each.</summary>
internal sealed class PropertyGrid : Grid
{
    public PropertyGrid(double captionWidth = 92)
    {
        ColumnDefinitions.Add(new ColumnDefinition(new GridLength(captionWidth)));
        ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        RowSpacing = 8;
        ColumnSpacing = 8;
    }

    /// <summary>Adds a row; returns <paramref name="editor"/>.</summary>
    public T Add<T>(string caption, T editor)
        where T : Control
    {
        var row = RowDefinitions.Count;
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var label = EditorUi.Caption(caption);
        label.VerticalAlignment = VerticalAlignment.Top;
        label.Margin = new Thickness(0, 7, 0, 0);
        SetRow(label, row);
        SetRow(editor, row);
        SetColumn(editor, 1);
        Children.Add(label);
        Children.Add(editor);
        return editor;
    }
}

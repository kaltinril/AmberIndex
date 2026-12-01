namespace AmberIndex.Editor;

using AmberIndex.Editor.Core;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Themes.DarkPro;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;
using V3Styling = Gum.Forms.DefaultVisuals.V3.Styling;

/// <summary>
/// The editor's own pieces on top of Gum's Dark Pro theme: tree and problem rows, the primary button, pills, swatches
/// and the details pane's label and value rows. Every color comes from <see cref="DarkProStyling"/> or the two status
/// colors below, so the look follows the theme.
/// </summary>
internal static class EditorVisuals
{
    public const float RowHeight = 24;

    // The theme has no status colors; these are the dark editor palette's error red and warning amber.
    public static readonly Color Danger = new(241, 76, 76);
    public static readonly Color Warning = new(204, 167, 0);

    private static DarkProColors Colors => DarkProStyling.ActiveStyle.Colors;

    /// <summary>Returns a text in the theme's font, as wide as its text unless <paramref name="width"/> is given (then it wraps).</summary>
    public static TextRuntime Text(string text, Color color, int? fontSize = null, bool bold = false, float? width = null)
    {
        var runtime = new TextRuntime();
        runtime.ApplyState(V3Styling.ActiveStyle.Text.Normal);
        runtime.Text = text;
        runtime.Color = color;
        if (fontSize is { } size)
        {
            runtime.FontSize = size;
        }

        runtime.IsBold = bold;
        runtime.HeightUnits = DimensionUnitType.RelativeToChildren;
        runtime.Height = 0;
        if (width is { } absolute)
        {
            runtime.WidthUnits = DimensionUnitType.Absolute;
            runtime.Width = absolute;
        }
        else
        {
            runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
            runtime.Width = 0;
        }

        return runtime;
    }

    /// <summary>Returns a glyph from the theme's icon font (chevrons, check marks), which the text font lacks.</summary>
    public static TextRuntime Icon(string glyph, Color color, int fontSize = 10)
    {
        // The font first: text set in the theme's text font would be measured, and reported missing, in a font without it.
        var icon = Text(string.Empty, color, fontSize);
        icon.Font = DarkProStyling.ActiveStyle.Text.IconFontFamily;
        icon.Text = glyph;
        return icon;
    }

    /// <summary>Returns a small rounded label, such as the tree's <c>error</c> and <c>deprecated</c> markers.</summary>
    public static RectangleRuntime Pill(string text, Color fill, Color textColor)
    {
        var pill = Shape(fill, cornerRadius: 7);
        pill.WidthUnits = DimensionUnitType.RelativeToChildren;
        pill.Width = 8;
        pill.HeightUnits = DimensionUnitType.Absolute;
        pill.Height = 15;
        var label = Text(text, textColor, fontSize: 11);
        label.X = 4;
        CenterVertically(label);
        pill.AddChild(label);
        return pill;
    }

    /// <summary>Returns a square of a color token's color, or null when it has none.</summary>
    public static RectangleRuntime? Swatch(TokenColor? color, float size)
    {
        if (color is not { } value || !value.TryToSrgbBytes(out var red, out var green, out var blue, out var alpha))
        {
            return null;
        }

        var swatch = Shape(new Color(red, green, blue, alpha), cornerRadius: 3);
        swatch.Width = size;
        swatch.Height = size;
        swatch.StrokeWidth = 1;
        swatch.StrokeColor = Colors.BorderHover;
        return swatch;
    }

    /// <summary>Returns a container that lays its children out in a row (or a column), sized to them, taking no clicks.</summary>
    public static ContainerRuntime Stack(bool horizontal, float spacing)
    {
        var stack = new ContainerRuntime
        {
            ChildrenLayout = horizontal ? ChildrenLayout.LeftToRightStack : ChildrenLayout.TopToBottomStack,
            StackSpacing = spacing,
            WidthUnits = DimensionUnitType.RelativeToChildren,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            Width = 0,
            Height = 0,
        };

        // A container takes clicks by default, which would stop them reaching the row or list behind it.
        stack.HasEvents = false;
        return stack;
    }

    /// <summary>Returns a details row: a muted label column and a bright value, with an optional swatch before the value.</summary>
    public static ContainerRuntime DetailRow(string label, string value, float width, Color? valueColor = null, TokenColor? swatch = null)
    {
        const float LabelWidth = 150;
        var row = Stack(horizontal: true, spacing: 8);
        row.AddChild(Text(label, Colors.Muted, width: LabelWidth));
        var valueWidth = width - LabelWidth - 8;
        if (Swatch(swatch, 16) is { } square)
        {
            row.AddChild(square);
            valueWidth -= 24;
        }

        row.AddChild(Text(value, valueColor ?? Colors.Text, width: valueWidth));
        return row;
    }

    /// <summary>Returns a callout for a problem at the selected token: an error in red, a warning in amber.</summary>
    public static ContainerRuntime Callout(TokenError error, float width)
    {
        var color = error.Severity == TokenErrorSeverity.Error ? Danger : Warning;
        var box = new ContainerRuntime
        {
            WidthUnits = DimensionUnitType.Absolute,
            Width = width,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            Height = 16,
        };
        box.HasEvents = false;
        var fill = Shape(new Color(color.R, color.G, color.B, (byte)40), cornerRadius: 4);
        FillParent(fill);
        fill.StrokeWidth = 1;
        fill.StrokeColor = color;
        box.AddChild(fill);
        var line = Stack(horizontal: true, spacing: 8);
        line.X = 10;
        line.Y = 8;
        line.AddChild(Icon(error.Severity == TokenErrorSeverity.Error ? "✕" : "▲", color, fontSize: 12));
        line.AddChild(Text(error.Kind + ": " + error.Message, Colors.Text, width: width - 44));
        box.AddChild(line);
        return box;
    }

    public static RectangleRuntime Shape(Color fill, float cornerRadius)
    {
        var shape = new RectangleRuntime
        {
            IsFilled = true,
            FillColor = fill,
            StrokeWidth = 0,
            CornerRadius = cornerRadius,
        };
        shape.WidthUnits = DimensionUnitType.Absolute;
        shape.HeightUnits = DimensionUnitType.Absolute;
        return shape;
    }

    public static void CenterVertically(GraphicalUiElement element)
    {
        element.YUnits = GeneralUnitType.PixelsFromMiddle;
        element.YOrigin = VerticalAlignment.Center;
        element.Y = 0;
    }

    private static void FillParent(GraphicalUiElement element)
    {
        element.WidthUnits = DimensionUnitType.RelativeToParent;
        element.HeightUnits = DimensionUnitType.RelativeToParent;
        element.Width = 0;
        element.Height = 0;
    }
}

/// <summary>
/// A tree row: indent, a chevron on groups, a swatch on colors, the name, pills for errors, deprecation and inheritance,
/// and the type at the right. It keeps the Dark Pro row's hover and selection.
/// </summary>
internal sealed class TokenRowVisual : Gum.Themes.DarkPro.ListBoxItemVisual
{
    private const float Indent = 14;

    public TokenRowVisual(TokenNodeViewModel node)
    {
        var colors = DarkProStyling.ActiveStyle.Colors;
        HeightUnits = DimensionUnitType.Absolute;
        Height = EditorVisuals.RowHeight;

        var line = EditorVisuals.Stack(horizontal: true, spacing: 6);
        line.X = 6 + (node.Depth * Indent);
        line.HeightUnits = DimensionUnitType.RelativeToParent;
        line.Height = 0;

        var chevron = EditorVisuals.Icon(node.IsGroup ? (node.IsExpanded ? "▼" : "▶") : string.Empty, colors.Muted);
        chevron.WidthUnits = DimensionUnitType.Absolute;
        chevron.Width = 10;
        Center(line, chevron);

        if (EditorVisuals.Swatch(node.Color, 12) is { } swatch)
        {
            Center(line, swatch);
        }

        // The theme's row text, so its hover and selection colors still apply; it is placed in the row's line.
        TextInstance.Parent = null;
        TextInstance.Text = node.Name;
        TextInstance.X = 0;
        TextInstance.XUnits = GeneralUnitType.PixelsFromSmall;
        TextInstance.WidthUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Width = 0;
        TextInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Height = 0;
        Center(line, TextInstance);

        if (node.IsInError)
        {
            Center(line, EditorVisuals.Pill("error", EditorVisuals.Danger, colors.Background));
        }

        if (node.IsDeprecated)
        {
            Center(line, EditorVisuals.Pill("deprecated", EditorVisuals.Warning, colors.Background));
        }

        if (node.IsInherited)
        {
            Center(line, EditorVisuals.Pill("inherited", colors.Surface2, colors.Muted));
        }

        AddChild(line);

        if (!node.IsGroup && node.Type is { } type)
        {
            var badge = EditorVisuals.Text(type, colors.Muted, fontSize: 11);
            badge.XUnits = GeneralUnitType.PixelsFromLarge;
            badge.XOrigin = HorizontalAlignment.Right;
            badge.X = -8;
            EditorVisuals.CenterVertically(badge);
            AddChild(badge);
        }
    }

    private static void Center(ContainerRuntime line, GraphicalUiElement child)
    {
        EditorVisuals.CenterVertically(child);
        line.AddChild(child);
    }
}

/// <summary>A problems row: a red or amber severity mark, the location in muted text, then the message.</summary>
internal sealed class ProblemRowVisual : Gum.Themes.DarkPro.ListBoxItemVisual
{
    public ProblemRowVisual(TokenError error)
    {
        var colors = DarkProStyling.ActiveStyle.Colors;
        HeightUnits = DimensionUnitType.Absolute;
        Height = EditorVisuals.RowHeight;

        var line = EditorVisuals.Stack(horizontal: true, spacing: 10);
        line.X = 8;
        line.HeightUnits = DimensionUnitType.RelativeToParent;
        line.Height = 0;

        var isError = error.Severity == TokenErrorSeverity.Error;
        var mark = EditorVisuals.Icon(isError ? "✕" : "▲", isError ? EditorVisuals.Danger : EditorVisuals.Warning, fontSize: 12);
        EditorVisuals.CenterVertically(mark);
        line.AddChild(mark);

        var location = EditorVisuals.Text(
            error.Line + ":" + error.Column + (error.Path is { Length: > 0 } path ? "  " + path : string.Empty), colors.Muted);
        EditorVisuals.CenterVertically(location);
        line.AddChild(location);

        TextInstance.Parent = null;
        TextInstance.Text = error.Kind + ": " + error.Message;
        TextInstance.X = 0;
        TextInstance.XUnits = GeneralUnitType.PixelsFromSmall;
        TextInstance.WidthUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Width = 0;
        TextInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Height = 0;
        EditorVisuals.CenterVertically(TextInstance);
        line.AddChild(TextInstance);

        AddChild(line);
    }
}

/// <summary>The theme's button filled with the accent color, for the main action (Save); the theme has no such variant.</summary>
internal sealed class PrimaryButtonVisual : Gum.Themes.DarkPro.ButtonVisual
{
    public PrimaryButtonVisual()
    {
        var colors = DarkProStyling.ActiveStyle.Colors;
        var fill = (RectangleRuntime)GetGraphicalUiElementByName("DarkProFill")!;
        var border = (RectangleRuntime)GetGraphicalUiElementByName("DarkProBorder")!;

        // Each state runs the theme's own (focus ring, text color) and then paints the accent over its fill.
        Repaint(States.Enabled, colors.Accent);
        Repaint(States.Focused, colors.Accent);
        Repaint(States.Highlighted, colors.HoverAccent);
        Repaint(States.HighlightedFocused, colors.HoverAccent);
        Repaint(States.Pushed, colors.AccentPressed);
        Repaint(States.Disabled, colors.DisabledFill);
        Repaint(States.DisabledFocused, colors.DisabledFill);

        // The theme applied its Enabled state while constructing, before these were wired.
        fill.FillColor = colors.Accent;
        border.StrokeColor = colors.Accent;

        void Repaint(Gum.DataTypes.Variables.StateSave state, Color color)
        {
            var theme = state.Apply;
            state.Apply = () =>
            {
                theme?.Invoke();
                fill.FillColor = color;
                border.StrokeColor = color;
            };
        }
    }
}

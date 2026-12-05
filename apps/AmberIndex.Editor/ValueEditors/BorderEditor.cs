namespace AmberIndex.Editor.ValueEditors;

using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>The <c>border</c> editor (spec 9.4): color, width and style, grouped, with a preview.</summary>
public sealed class BorderEditor : ValueEditor<TokenBorder>
{
    private readonly ColorEditor color;
    private readonly DimensionEditor width;
    private readonly StrokeStyleEditor style;
    private readonly BorderPreview preview;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public BorderEditor(TokenBorder value)
        : base(value)
    {
        color = Track(new ColorEditor(value.Color) { Name = "ColorEditor", IsCompact = true });
        color.ValueCommitted += (_, e) => TryCommit(() => new TokenBorder((TokenColor)e.Value, TypedValue.Width, TypedValue.Style));
        color.ValuePreview += (_, e) => Preview(new TokenBorder((TokenColor)e.Value, TypedValue.Width, TypedValue.Style));
        width = Track(new DimensionEditor(value.Width) { Name = "WidthEditor", AccessibleName = "Border width" });
        width.ValueCommitted += (_, e) => TryCommit(() => new TokenBorder(TypedValue.Color, (TokenDimension)e.Value, TypedValue.Style));
        width.ValuePreview += (_, e) => Preview(new TokenBorder(TypedValue.Color, (TokenDimension)e.Value, TypedValue.Style));
        style = Track(new StrokeStyleEditor(value.Style) { Name = "StyleEditor" });
        style.ValueCommitted += (_, e) => TryCommit(() => new TokenBorder(TypedValue.Color, TypedValue.Width, (TokenStrokeStyle)e.Value));
        style.ValuePreview += (_, e) => Preview(new TokenBorder(TypedValue.Color, TypedValue.Width, (TokenStrokeStyle)e.Value));

        var grid = new PropertyGrid(64);
        grid.Add("Color", color);
        grid.Add("Width", width).HorizontalAlignment = HorizontalAlignment.Left;
        width.Width = 200;
        grid.Add("Style", style);
        preview = new BorderPreview { Name = "BorderPreview" };
        var frame = new Border { Classes = { "ve-preview" }, Child = preview, VerticalAlignment = VerticalAlignment.Top };
        Body = EditorUi.Row((grid, EditorUi.Star), (frame, EditorUi.Auto));
        FormMaxWidth = 560;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "border";

    private protected override void Show(TokenBorder value)
    {
        color.Value = value.Color;
        width.Value = value.Width;
        style.Value = value.Style;
        preview.Border = value;
    }

    private void Preview(TokenBorder value)
    {
        preview.Border = value;
        RaisePreview(value);
    }
}

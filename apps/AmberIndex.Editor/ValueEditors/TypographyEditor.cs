namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

/// <summary>
/// The <c>typography</c> editor (spec 9.8): font family, size, weight, letter spacing and line height, grouped, with a
/// sample line drawn in them (the family when it is installed or is the editor's own Inter; a rem as 16 px).
/// </summary>
public sealed class TypographyEditor : ValueEditor<TokenTypography>
{
    private const double RemPixels = 16;

    private readonly FontFamilyEditor family;
    private readonly DimensionEditor size;
    private readonly FontWeightEditor weight;
    private readonly DimensionEditor letterSpacing;
    private readonly NumberEditor lineHeight;
    private readonly TextBlock sample;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public TypographyEditor(TokenTypography value)
        : base(value)
    {
        family = Track(new FontFamilyEditor(value.FontFamily) { Name = "FontFamilyEditor" });
        family.ValueCommitted += (_, e) => TryCommit(() => With(family: (TokenFontFamily)e.Value));
        size = Track(new DimensionEditor(value.FontSize) { Name = "FontSizeEditor", AccessibleName = "Font size" });
        size.ValueCommitted += (_, e) => TryCommit(() => With(size: (TokenDimension)e.Value));
        size.ValuePreview += (_, e) => Preview(With(size: (TokenDimension)e.Value));
        weight = Track(new FontWeightEditor(value.FontWeight) { Name = "FontWeightEditor" });
        weight.ValueCommitted += (_, e) => TryCommit(() => With(weight: (TokenFontWeight)e.Value));
        weight.ValuePreview += (_, e) => Preview(With(weight: (TokenFontWeight)e.Value));
        letterSpacing = Track(new DimensionEditor(value.LetterSpacing) { Name = "LetterSpacingEditor", AccessibleName = "Letter spacing" });
        letterSpacing.ValueCommitted += (_, e) => TryCommit(() => With(letterSpacing: (TokenDimension)e.Value));
        letterSpacing.ValuePreview += (_, e) => Preview(With(letterSpacing: (TokenDimension)e.Value));
        lineHeight = Track(new NumberEditor(value.LineHeight) { Name = "LineHeightEditor" });
        lineHeight.Field.AccessibleName = "Line height, a multiple of the font size";
        lineHeight.Field.Step = 0.1;
        lineHeight.Field.DragStep = 0.01;
        lineHeight.ValueCommitted += (_, e) => TryCommit(() => With(lineHeight: (double)e.Value));
        lineHeight.ValuePreview += (_, e) => Preview(With(lineHeight: (double)e.Value));

        sample = new TextBlock
        {
            Name = "SampleText",
            Text = "The quick brown fox jumps over the lazy dog",
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var frame = new Border { Classes = { "ve-preview" }, Padding = new Thickness(14, 10), Child = sample, ClipToBounds = true };
        ToolTip.SetTip(frame, "Sample: drawn in the family when it is installed, else in the editor's default face");

        var grid = new PropertyGrid(96);
        grid.Add("Font family", family);
        grid.Add("Size", size).HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        grid.Add("Weight", weight);
        grid.Add("Letter spacing", letterSpacing).HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        grid.Add("Line height", lineHeight).HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        size.Width = 200;
        letterSpacing.Width = 200;
        lineHeight.Width = 120;
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(frame);
        panel.Children.Add(grid);
        Body = panel;
        FormMaxWidth = 520;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "typography";

    private static double Pixels(TokenDimension dimension) => dimension.Unit == TokenDimensionUnit.Rem ? dimension.Value * RemPixels : dimension.Value;

    // The family's names in order, Inter mapped to the editor's embedded face, then the default face as the last fallback.
    private static FontFamily SampleFamily(TokenFontFamily family)
    {
        var names = family.Names
            .Where(n => n.Trim().Length > 0 && n.IndexOfAny([',', '#', '$']) < 0)
            .Select(n => n.Trim().Equals("Inter", StringComparison.OrdinalIgnoreCase) ? "fonts:Inter#Inter" : n.Trim());
        try
        {
            return FontFamily.Parse(string.Join(", ", names.Append("$Default")));
        }
        catch (ArgumentException)
        {
            return FontFamily.Default;
        }
    }

    private TokenTypography With(TokenFontFamily? family = null, TokenDimension? size = null, TokenFontWeight? weight = null, TokenDimension? letterSpacing = null, double? lineHeight = null)
    {
        var t = TypedValue;
        return new TokenTypography(family ?? t.FontFamily, size ?? t.FontSize, weight ?? t.FontWeight, letterSpacing ?? t.LetterSpacing, lineHeight ?? t.LineHeight);
    }

    private void Preview(TokenTypography value)
    {
        ShowSample(value);
        RaisePreview(value);
    }

    private void ShowSample(TokenTypography value)
    {
        var fontSize = Math.Clamp(Pixels(value.FontSize), 4, 96);
        sample.FontFamily = SampleFamily(value.FontFamily);
        sample.FontSize = fontSize;
        sample.FontWeight = (FontWeight)(int)Math.Round(Math.Clamp(value.FontWeight.Value, 1, 1000));
        sample.LetterSpacing = Math.Clamp(Pixels(value.LetterSpacing), -fontSize, fontSize);
        sample.LineHeight = double.IsFinite(value.LineHeight) && value.LineHeight > 0 ? fontSize * value.LineHeight : double.NaN;
    }

    private protected override void Show(TokenTypography value)
    {
        family.Value = value.FontFamily;
        size.Value = value.FontSize;
        weight.Value = value.FontWeight;
        letterSpacing.Value = value.LetterSpacing;
        lineHeight.Value = value.LineHeight;
        ShowSample(value);
    }
}

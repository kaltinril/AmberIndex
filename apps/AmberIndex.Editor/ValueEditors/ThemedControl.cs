namespace AmberIndex.Editor.ValueEditors;

using Avalonia.Controls;
using Avalonia.Media;

/// <summary>A drawn control that paints with the palette's brushes from App.axaml and redraws when the theme changes.</summary>
public abstract class ThemedControl : Control
{
    private protected ThemedControl() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>Returns the palette brush <paramref name="key"/> for the current theme, or <paramref name="fallback"/>.</summary>
    private protected IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var found) && found is IBrush brush ? brush : fallback;
}

namespace AmberIndex.Editor;

using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

/// <summary>Turns a <c>color</c> token's resolved <see cref="TokenColor"/> into a brush for its swatch; null for none.</summary>
public sealed class TokenColorBrushConverter : IValueConverter
{
    /// <summary>Gets the shared instance.</summary>
    public static TokenColorBrushConverter Instance { get; } = new();

    /// <inheritdoc/>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is TokenColor color && color.TryToSrgbBytes(out var red, out var green, out var blue, out var alpha)
            ? new ImmutableSolidColorBrush(Color.FromArgb(alpha, red, green, blue))
            : null;

    /// <inheritdoc/>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

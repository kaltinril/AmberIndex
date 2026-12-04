namespace AmberIndex.Editor.Shell;

using System;
using Avalonia;
using Avalonia.Controls;

/// <summary>
/// Applies the saved theme to a window or a browser view's top level and saves each later choice (the header's theme
/// toggle sets the top level's <see cref="TopLevel.RequestedThemeVariant"/>), so the editor reopens in the theme it was
/// left in.
/// </summary>
public static class ThemePersistence
{
    /// <summary>Applies the saved theme and saves each change of the top level's requested theme.</summary>
    /// <returns>Disposing it stops saving changes.</returns>
    public static IDisposable Attach(TopLevel topLevel, EditorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(topLevel);
        ArgumentNullException.ThrowIfNull(settings);
        topLevel.RequestedThemeVariant = EditorSettings.ToThemeVariant(settings.Theme);

        void OnChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == TopLevel.RequestedThemeVariantProperty)
            {
                settings.Theme = EditorSettings.FromThemeVariant(topLevel.RequestedThemeVariant);
                settings.Save();
            }
        }

        topLevel.PropertyChanged += OnChanged;
        return new Subscription(() => topLevel.PropertyChanged -= OnChanged);
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}

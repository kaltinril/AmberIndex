namespace AmberIndex.Editor.Shell;

using System;
using Avalonia.Styling;

/// <summary>
/// The editor's settings over an <see cref="ISettingsStore"/>: the theme, the desktop window's placement, the pane sizes,
/// whether the problems panel is open, the last folder and the recent files. Each property reads the store, so a missing
/// or damaged value reads as its default. Call <see cref="Save"/> to write changes (the desktop head does on close).
/// </summary>
public sealed class EditorSettings
{
    private const string ThemeKey = "theme";
    private const string WindowXKey = "window.x";
    private const string WindowYKey = "window.y";
    private const string WindowWidthKey = "window.width";
    private const string WindowHeightKey = "window.height";
    private const string WindowMaximizedKey = "window.maximized";
    private const string TreePaneWidthKey = "panes.treeWidth";
    private const string ProblemsPaneHeightKey = "panes.problemsHeight";
    private const string ProblemsOpenKey = "problems.open";
    private const string LastDirectoryKey = "lastDirectory";
    private const string ColorChannelsAsBytesKey = "color.channelsAsBytes";

    /// <summary>Creates the settings over a store.</summary>
    /// <param name="store">Where the settings are kept.</param>
    /// <param name="pathComparer">How recent file paths are compared; <see langword="null"/> for the running system's.</param>
    public EditorSettings(ISettingsStore store, StringComparer? pathComparer = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        Store = store;
        RecentFiles = new RecentFiles(store, pathComparer);
    }

    /// <summary>Gets the store the settings are kept in.</summary>
    public ISettingsStore Store { get; }

    /// <summary>Gets the recent files.</summary>
    public RecentFiles RecentFiles { get; }

    /// <summary>Gets or sets the theme the user picked.</summary>
    public EditorTheme Theme
    {
        get => Store.Get(ThemeKey) switch
        {
            "light" => EditorTheme.Light,
            "dark" => EditorTheme.Dark,
            _ => EditorTheme.System,
        };
        set => Store.Set(ThemeKey, value switch
        {
            EditorTheme.Light => "light",
            EditorTheme.Dark => "dark",
            _ => null,
        });
    }

    /// <summary>Gets or sets the desktop window's last placement, or <see langword="null"/> before it was first closed.</summary>
    public WindowPlacement? Window
    {
        get => ReadWindow();
        set => WriteWindow(value);
    }

    /// <summary>Gets or sets the token tree pane's width in device independent pixels, or <see langword="null"/> for the default.</summary>
    public double? TreePaneWidth
    {
        get => PositiveOrNull(Store.GetDouble(TreePaneWidthKey));
        set => Store.SetDouble(TreePaneWidthKey, value);
    }

    /// <summary>Gets or sets the problems panel's height in device independent pixels, or <see langword="null"/> for the default.</summary>
    public double? ProblemsPaneHeight
    {
        get => PositiveOrNull(Store.GetDouble(ProblemsPaneHeightKey));
        set => Store.SetDouble(ProblemsPaneHeightKey, value);
    }

    /// <summary>Gets or sets whether the problems panel is open; open until the user closes it.</summary>
    public bool ProblemsOpen
    {
        get => Store.GetBoolean(ProblemsOpenKey) ?? true;
        set => Store.SetBoolean(ProblemsOpenKey, value);
    }

    /// <summary>Gets or sets whether the color editor shows sRGB channels as 0 to 255 (true, the default) rather than 0 to 1.</summary>
    public bool ColorChannelsAsBytes
    {
        get => Store.GetBoolean(ColorChannelsAsBytesKey) ?? true;
        set => Store.SetBoolean(ColorChannelsAsBytesKey, value);
    }

    /// <summary>Gets or sets the folder the last file was opened from or saved to, or <see langword="null"/>.</summary>
    public string? LastDirectory
    {
        get => Store.Get(LastDirectoryKey) is { Length: > 0 } directory ? directory : null;
        set => Store.Set(LastDirectoryKey, string.IsNullOrEmpty(value) ? null : value);
    }

    /// <summary>Gets the Avalonia theme variant of a theme.</summary>
    public static ThemeVariant ToThemeVariant(EditorTheme theme) => theme switch
    {
        EditorTheme.Light => ThemeVariant.Light,
        EditorTheme.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>Gets the theme of an Avalonia theme variant: light, dark, or the system's for anything else.</summary>
    public static EditorTheme FromThemeVariant(ThemeVariant? variant) =>
        variant == ThemeVariant.Light ? EditorTheme.Light : variant == ThemeVariant.Dark ? EditorTheme.Dark : EditorTheme.System;

    /// <summary>Writes the changes where they persist.</summary>
    public void Save() => Store.Flush();

    private static double? PositiveOrNull(double? value) => value > 0 ? value : null;

    private WindowPlacement? ReadWindow()
    {
        if (Store.GetInt32(WindowXKey) is not { } x
            || Store.GetInt32(WindowYKey) is not { } y
            || PositiveOrNull(Store.GetDouble(WindowWidthKey)) is not { } width
            || PositiveOrNull(Store.GetDouble(WindowHeightKey)) is not { } height)
        {
            return null;
        }

        return new WindowPlacement(x, y, width, height, Store.GetBoolean(WindowMaximizedKey) ?? false);
    }

    private void WriteWindow(WindowPlacement? value)
    {
        Store.SetInt32(WindowXKey, value?.X);
        Store.SetInt32(WindowYKey, value?.Y);
        Store.SetDouble(WindowWidthKey, value?.Width);
        Store.SetDouble(WindowHeightKey, value?.Height);
        Store.SetBoolean(WindowMaximizedKey, value?.IsMaximized);
    }
}

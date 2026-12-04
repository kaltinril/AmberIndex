namespace AmberIndex.Editor.Desktop;

using System.IO;
using AmberIndex.Editor.Shell;
using Avalonia.Controls;

/// <summary>
/// The desktop's shell services for the window: its settings file, the theme and window placement restored and saved,
/// and the recent files kept as files are opened and saved as.
/// </summary>
internal static class DesktopShell
{
    /// <summary>Reads the settings from the user's settings file (defaults when it is missing or damaged).</summary>
    public static EditorSettings LoadSettings() => new(new JsonSettingsStore(new AppDataSettingsFile()));

    /// <summary>Wires the shell into the window before it is shown; the settings are saved when it closes.</summary>
    public static void Attach(Window window, CommandLineFileAccess files, MainViewModel viewModel, EditorSettings settings)
    {
        files.FileOpened += path => Remember(settings, path);
        files.FileSavedAs += path => Remember(settings, path);

        // A recent file opens through the toolbar's own open (unsaved changes are asked about first), which takes the
        // queued path instead of showing the dialog.
        var recent = new PendingOpenPath();
        files.NextPath = recent.Take;
        EditorShell.SetShell(window, new EditorShell(settings, ShortcutPlatform.Detect(), path => recent.OpenAsync(path, viewModel.OpenAsync), File.Exists));
        ThemePersistence.Attach(window, settings);
        WindowPlacementTracker.Attach(window, settings);
        window.Closed += (_, _) => settings.Save();
    }

    private static void Remember(EditorSettings settings, string path)
    {
        settings.LastDirectory = Path.GetDirectoryName(path);
        settings.RecentFiles.Add(path);
    }
}

namespace AmberIndex.Editor.Shell;

using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Platform.Storage;

/// <summary>
/// What a head gives the editor's shell: the settings, the shortcut platform and, on the desktop, how to open a recent
/// file. The head sets it on its window or view (<see cref="SetShell"/>); it is inherited, so any control inside reads it
/// with <see cref="GetShell"/> once attached (MainView, in <c>OnAttachedToVisualTree</c>).
/// </summary>
/// <param name="settings">The editor's settings.</param>
/// <param name="platform">The platform whose shortcuts the commands get.</param>
/// <param name="openRecentAsync">
/// Opens a recent file through the same open the toolbar runs (asking about unsaved changes first); <see langword="null"/>
/// where there are no recent files (the browser).
/// </param>
/// <param name="fileExists">Whether a recent file still exists; <see langword="null"/> where there are no recent files.</param>
/// <param name="openDroppedAsync">
/// Opens a token file dropped on the view that has no local path (the browser's), through the same open the toolbar
/// runs; <see langword="null"/> where a dropped file opens by its path (<paramref name="openRecentAsync"/>) or not at all.
/// </param>
public sealed class EditorShell(
    EditorSettings settings,
    ShortcutPlatform platform,
    Func<string, Task<bool>>? openRecentAsync = null,
    Func<string, bool>? fileExists = null,
    Func<IStorageItem, Task<bool>>? openDroppedAsync = null)
{
    /// <summary>Defines the inherited <c>EditorShell.Shell</c> attached property.</summary>
    public static readonly AttachedProperty<EditorShell?> ShellProperty =
        AvaloniaProperty.RegisterAttached<EditorShell, AvaloniaObject, EditorShell?>("Shell", inherits: true);

    /// <summary>Gets the editor's settings.</summary>
    public EditorSettings Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    /// <summary>Gets the platform whose shortcuts the commands get.</summary>
    public ShortcutPlatform Platform { get; } = platform ?? throw new ArgumentNullException(nameof(platform));

    /// <summary>Gets whether the head has recent files (the desktop); the browser has none.</summary>
    public bool HasRecentFiles => openRecentAsync is not null && fileExists is not null;

    /// <summary>Gets how a dropped file with no local path opens, or <see langword="null"/>.</summary>
    public Func<IStorageItem, Task<bool>>? OpenDroppedAsync { get; } = openDroppedAsync;

    /// <summary>Gets whether a recent file still exists (<c>File.Exists</c> on the desktop; always false without recent files).</summary>
    public Func<string, bool> FileExists { get; } = fileExists ?? (static _ => false);

    /// <summary>Gets the shell set on the object or inherited from its ancestors, or <see langword="null"/>.</summary>
    public static EditorShell? GetShell(AvaloniaObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(ShellProperty);
    }

    /// <summary>Sets the shell on a window or view, for every control inside it.</summary>
    public static void SetShell(AvaloniaObject element, EditorShell? shell)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ShellProperty, shell);
    }

    /// <summary>Creates an empty command registry for this platform, for the integrator to fill.</summary>
    public CommandRegistry CreateRegistry() => new(Platform);

    /// <summary>Opens a recent file; returns <see langword="false"/> when the user kept unsaved changes or the head has no recent files.</summary>
    public Task<bool> OpenRecentAsync(string path) => openRecentAsync?.Invoke(path) ?? Task.FromResult(false);
}

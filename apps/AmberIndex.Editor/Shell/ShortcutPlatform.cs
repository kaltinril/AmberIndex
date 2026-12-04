namespace AmberIndex.Editor.Shell;

using System;
using Avalonia;
using Avalonia.Input;

/// <summary>
/// The keyboard convention a shortcut follows: Ctrl on Windows and Linux, Cmd (<see cref="KeyModifiers.Meta"/>) on
/// macOS, where shortcuts are also shown as symbols.
/// </summary>
public sealed class ShortcutPlatform
{
    private ShortcutPlatform(string name, KeyModifiers commandModifier, bool isMac)
    {
        Name = name;
        CommandModifier = commandModifier;
        IsMac = isMac;
    }

    /// <summary>Gets Windows: Ctrl.</summary>
    public static ShortcutPlatform Windows { get; } = new("Windows", KeyModifiers.Control, isMac: false);

    /// <summary>Gets Linux and other desktops: Ctrl.</summary>
    public static ShortcutPlatform Linux { get; } = new("Linux", KeyModifiers.Control, isMac: false);

    /// <summary>Gets macOS: Cmd, shown as symbols.</summary>
    public static ShortcutPlatform MacOS { get; } = new("macOS", KeyModifiers.Meta, isMac: true);

    /// <summary>Gets the platform's name.</summary>
    public string Name { get; }

    /// <summary>Gets the modifier of command shortcuts: Ctrl, or Cmd on macOS.</summary>
    public KeyModifiers CommandModifier { get; }

    /// <summary>Gets whether this is macOS.</summary>
    public bool IsMac { get; }

    /// <summary>
    /// Gets the platform the app runs on, from Avalonia's hotkey configuration (which asks the operating system). In the
    /// browser the operating system is not known to .NET; the browser head asks the page instead (<see cref="ForMac"/>).
    /// </summary>
    public static ShortcutPlatform Detect()
    {
        var modifier = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers;
        if (OperatingSystem.IsMacOS() || modifier == KeyModifiers.Meta)
        {
            return MacOS;
        }

        return OperatingSystem.IsWindows() ? Windows : Linux;
    }

    /// <summary>Gets <see cref="MacOS"/> or <see cref="Windows"/>, for a host that knows only whether it runs on a Mac.</summary>
    public static ShortcutPlatform ForMac(bool isMac) => isMac ? MacOS : Windows;

    /// <inheritdoc/>
    public override string ToString() => Name;
}

namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;

/// <summary>
/// The shortcuts whose browser defaults the browser head prevents (save the page, open a file, print, find, downloads,
/// bookmark, the address bar's search), as the page's <c>shell.js</c> reads them: <c>ctrl+shift+s</c>, <c>meta+p</c>.
/// </summary>
/// <remarks>
/// Text editing shortcuts keep their defaults (the browser's text input needs them), and keys only plain shortcuts use
/// are left alone. Ctrl+N, Ctrl+W and Ctrl+T are never listed: no browser lets a page prevent them, so those commands
/// are reached from the palette and the toolbar. Firefox keeps Ctrl+Shift+P (a private window); Ctrl+K opens the palette
/// there.
/// </remarks>
public static class BrowserShortcuts
{
    /// <summary>Gets the shortcuts of the registry's commands to prevent the browser's defaults of.</summary>
    public static IReadOnlyList<string> Reserved(CommandRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return Reserved(registry.Commands.SelectMany(c => c.Gestures), registry.Platform);
    }

    /// <summary>Gets the shortcuts of every <see cref="StandardCommand"/> to prevent the browser's defaults of.</summary>
    public static IReadOnlyList<string> ForStandardCommands(ShortcutPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return Reserved(StandardCommand.All.SelectMany(c => StandardGestures.For(c.Id, platform)), platform);
    }

    private static List<string> Reserved(IEnumerable<KeyGesture> gestures, ShortcutPlatform platform)
    {
        var reserved = new List<string>();
        foreach (var gesture in gestures)
        {
            var modifiers = gesture.KeyModifiers;
            if ((modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0
                || IsTextEditing(gesture, platform)
                || IsKeptByTheBrowser(gesture, platform)
                || KeyName(gesture.Key) is not { } key)
            {
                continue;
            }

            var combination = (Has(modifiers, KeyModifiers.Control) ? "ctrl+" : string.Empty)
                + (Has(modifiers, KeyModifiers.Alt) ? "alt+" : string.Empty)
                + (Has(modifiers, KeyModifiers.Shift) ? "shift+" : string.Empty)
                + (Has(modifiers, KeyModifiers.Meta) ? "meta+" : string.Empty)
                + key;
            if (!reserved.Contains(combination))
            {
                reserved.Add(combination);
            }
        }

        return reserved;
    }

    private static bool Has(KeyModifiers modifiers, KeyModifiers flag) => (modifiers & flag) != 0;

    // Undo, redo, cut, copy, paste and select all are the browser's text input's own; Ctrl+D (a bookmark) is not.
    private static bool IsTextEditing(KeyGesture gesture, ShortcutPlatform platform) =>
        TextEditingGestures.Clashes(gesture, platform) && gesture.Key is not Key.D;

    private static bool IsKeptByTheBrowser(KeyGesture gesture, ShortcutPlatform platform) =>
        (gesture.KeyModifiers & ~KeyModifiers.Shift) == platform.CommandModifier && gesture.Key is Key.N or Key.W or Key.T;

    // KeyboardEvent.key, lower-cased, for the keys a command shortcut uses.
    private static string? KeyName(Key key) => key switch
    {
        >= Key.A and <= Key.Z => ((char)('a' + (key - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F12 => "f" + (key - Key.F1 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };
}

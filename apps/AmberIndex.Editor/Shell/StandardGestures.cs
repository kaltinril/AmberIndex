namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using Avalonia.Input;

/// <summary>
/// The standard shortcut of each <see cref="StandardCommand"/>, following the platform: Ctrl on Windows and Linux, Cmd on
/// macOS. A command's first gesture is the one the palette and tooltips show. Expand all, Collapse all and Toggle theme
/// have none (the palette and their buttons run them).
/// </summary>
/// <remarks>
/// In a browser, Ctrl+N, Ctrl+W, Ctrl+T and Ctrl+Shift+N, W or P (Firefox's private window) never reach the page: the
/// browser keeps them. Those commands stay reachable through the palette (Ctrl+K) and the toolbar.
/// </remarks>
public static class StandardGestures
{
    /// <summary>Gets the standard gestures of a command id; empty for a command with none or an id that is not standard.</summary>
    public static IReadOnlyList<KeyGesture> For(string id, ShortcutPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        var command = platform.CommandModifier;
        var shift = KeyModifiers.Shift;
        return id switch
        {
            "file.new" => [new(Key.N, command)],
            "file.open" => [new(Key.O, command)],
            "file.save" => [new(Key.S, command)],
            "file.saveAs" => [new(Key.S, command | shift)],
            "file.close" => [new(Key.W, command)],
            "edit.undo" => [new(Key.Z, command)],
            "edit.redo" when platform.IsMac => [new(Key.Z, command | shift), new(Key.Y, command)],
            "edit.redo" => [new(Key.Y, command), new(Key.Z, command | shift)],
            "edit.find" => [new(Key.F, command)],
            "edit.rename" => [new(Key.F2)],

            // A Mac keyboard's delete key is Backspace; Finder deletes with Cmd+Backspace.
            "edit.delete" when platform.IsMac => [new(Key.Delete), new(Key.Back, command)],
            "edit.delete" => [new(Key.Delete)],
            "edit.duplicate" => [new(Key.D, command)],
            "edit.copyPath" => [new(Key.C, command | shift)],
            "view.commandPalette" => [new(Key.P, command | shift), new(Key.K, command)],
            "go.token" => [new(Key.P, command)],
            "view.toggleProblems" => [new(Key.J, command)],
            "shell.dismiss" => [new(Key.Escape)],
            _ => [],
        };
    }
}

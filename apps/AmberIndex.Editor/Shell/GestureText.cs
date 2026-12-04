namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using Avalonia.Input;

/// <summary>A shortcut as the user reads it: <c>Ctrl+Shift+S</c> on Windows and Linux, <c>⇧⌘S</c> on macOS.</summary>
public static class GestureText
{
    /// <summary>Gets the shortcut's keys as shown one by one (the palette draws each as a key cap).</summary>
    public static IReadOnlyList<string> Parts(KeyGesture gesture, ShortcutPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        ArgumentNullException.ThrowIfNull(platform);
        var parts = new List<string>(4);
        var modifiers = gesture.KeyModifiers;

        // Each platform's own order: Ctrl, Alt, Shift, Win elsewhere; Control, Option, Shift, Command on a Mac.
        if (platform.IsMac)
        {
            AddIf(parts, modifiers, KeyModifiers.Control, "⌃");
            AddIf(parts, modifiers, KeyModifiers.Alt, "⌥");
            AddIf(parts, modifiers, KeyModifiers.Shift, "⇧");
            AddIf(parts, modifiers, KeyModifiers.Meta, "⌘");
        }
        else
        {
            AddIf(parts, modifiers, KeyModifiers.Control, "Ctrl");
            AddIf(parts, modifiers, KeyModifiers.Alt, "Alt");
            AddIf(parts, modifiers, KeyModifiers.Shift, "Shift");
            AddIf(parts, modifiers, KeyModifiers.Meta, "Win");
        }

        parts.Add(KeyName(gesture.Key, platform.IsMac));
        return parts;
    }

    /// <summary>Gets the shortcut as one string.</summary>
    public static string Format(KeyGesture gesture, ShortcutPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return string.Join(platform.IsMac ? string.Empty : "+", Parts(gesture, platform));
    }

    private static void AddIf(List<string> parts, KeyModifiers modifiers, KeyModifiers flag, string text)
    {
        if ((modifiers & flag) != 0)
        {
            parts.Add(text);
        }
    }

    private static string KeyName(Key key, bool mac) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (char)('0' + (key - Key.NumPad0)),
        Key.Delete => mac ? "⌦" : "Del",
        Key.Back => mac ? "⌫" : "Backspace",
        Key.Escape => "Esc",
        Key.Enter => mac ? "↩" : "Enter",
        Key.Tab => mac ? "⇥" : "Tab",
        Key.Space => "Space",
        Key.Left => mac ? "←" : "Left",
        Key.Right => mac ? "→" : "Right",
        Key.Up => mac ? "↑" : "Up",
        Key.Down => mac ? "↓" : "Down",
        Key.PageUp => "PgUp",
        Key.PageDown => "PgDn",
        Key.OemPlus or Key.Add => "+",
        Key.OemMinus or Key.Subtract => "-",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        _ => key.ToString(),
    };
}

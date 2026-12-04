namespace AmberIndex.Editor.Shell;

using System;
using Avalonia.Input;

/// <summary>
/// The shortcuts a focused text box owns: typing, caret movement and selection, delete, undo, redo, cut, copy, paste,
/// select all, and Ctrl+D. While a text box has the keyboard, a command bound to one of these does not run.
/// </summary>
public static class TextEditingGestures
{
    /// <summary>Gets whether the gesture belongs to a focused text box.</summary>
    public static bool Clashes(KeyGesture gesture, ShortcutPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        ArgumentNullException.ThrowIfNull(platform);
        var key = gesture.Key;
        var modifiers = gesture.KeyModifiers;
        if (IsCaretOrDeletion(key))
        {
            // With any modifiers: Ctrl+Left moves by word, Shift+Home selects, Alt+Backspace deletes a word on a Mac.
            return true;
        }

        if ((modifiers & ~KeyModifiers.Shift) == KeyModifiers.None)
        {
            // Typing: anything that is not a function key, Escape or a shortcut-only key.
            return !(key is >= Key.F1 and <= Key.F24 or Key.Escape or Key.Tab or Key.None);
        }

        if (modifiers == (platform.CommandModifier | KeyModifiers.Shift))
        {
            return key == Key.Z;
        }

        return modifiers == platform.CommandModifier && key is Key.Z or Key.Y or Key.C or Key.X or Key.V or Key.A or Key.D;
    }

    private static bool IsCaretOrDeletion(Key key) =>
        key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown
            or Key.Delete or Key.Back;
}

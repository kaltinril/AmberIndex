namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

/// <summary>
/// Installs a registry's shortcuts as key bindings on a window, a browser view's top level or any control, so each
/// gesture runs its command while the keyboard is anywhere inside it. While a text box has the keyboard, a gesture that
/// edits text (<see cref="TextEditingGestures"/>: Ctrl+Z, Y, C, D, Delete and the like) stays with the text box.
/// </summary>
public static class ShortcutInstaller
{
    /// <summary>Binds every gesture of every command in the registry.</summary>
    /// <param name="target">Where the shortcuts apply: the window, or the browser view's top level.</param>
    /// <param name="registry">The commands.</param>
    /// <returns>Disposing it removes the bindings again.</returns>
    /// <remarks>Commands added to the registry later are not bound; install after the registry is filled.</remarks>
    public static IDisposable Install(InputElement target, CommandRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(registry);
        var bindings = new List<KeyBinding>();
        foreach (var command in registry.Commands)
        {
            foreach (var gesture in command.Gestures)
            {
                var binding = new KeyBinding
                {
                    Gesture = gesture,
                    Command = new GestureCommand(command, TextEditingGestures.Clashes(gesture, registry.Platform), target),
                };
                bindings.Add(binding);
                target.KeyBindings.Add(binding);
            }
        }

        return new Installation(target, bindings);
    }

    private static bool TextBoxHasFocus(InputElement target)
    {
        var focused = TopLevel.GetTopLevel(target as Visual)?.FocusManager?.GetFocusedElement() as Visual;
        return focused is TextBox || focused?.FindAncestorOfType<TextBox>() is not null;
    }

    /// <summary>The command a key binding runs: the editor command, unless a text box owns the gesture right now.</summary>
    private sealed class GestureCommand(EditorCommand command, bool clashesWithText, InputElement target) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => ((ICommand)command).CanExecuteChanged += value;
            remove => ((ICommand)command).CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter) => command.CanExecute() && !(clashesWithText && TextBoxHasFocus(target));

        public void Execute(object? parameter)
        {
            if (CanExecute(parameter))
            {
                command.Execute();
            }
        }
    }

    private sealed class Installation(InputElement target, List<KeyBinding> bindings) : IDisposable
    {
        public void Dispose()
        {
            foreach (var binding in bindings)
            {
                target.KeyBindings.Remove(binding);
            }

            bindings.Clear();
        }
    }
}

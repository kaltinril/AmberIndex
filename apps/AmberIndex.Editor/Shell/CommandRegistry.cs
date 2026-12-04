namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia.Input;

/// <summary>
/// The editor's commands, in the order the palette lists them. The integrator adds each command once; the standard ones
/// get the platform's shortcuts (<see cref="StandardGestures"/>). <see cref="ShortcutInstaller"/> binds the shortcuts and
/// <see cref="CommandPalette"/> lists the commands.
/// </summary>
/// <param name="platform">The platform whose shortcuts the commands get; <see langword="null"/> for the running one.</param>
public sealed class CommandRegistry(ShortcutPlatform? platform = null)
{
    private readonly List<EditorCommand> commands = [];
    private readonly Dictionary<string, EditorCommand> byId = new(StringComparer.Ordinal);

    /// <summary>Gets the platform whose shortcuts the commands get.</summary>
    public ShortcutPlatform Platform { get; } = platform ?? ShortcutPlatform.Detect();

    /// <summary>Gets the commands in the order they were added.</summary>
    public IReadOnlyList<EditorCommand> Commands => commands;

    /// <summary>Adds a standard command with the platform's shortcuts.</summary>
    /// <exception cref="ArgumentException">A command with the same id was already added.</exception>
    public EditorCommand Add(StandardCommand command, Action execute, Func<bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        return Add(new EditorCommand(
            command.Id,
            command.Title,
            command.Category,
            execute,
            canExecute,
            command.IconKey,
            StandardGestures.For(command.Id, Platform),
            Platform)
        {
            ShowInPalette = command != StandardCommand.Dismiss,
        });
    }

    /// <summary>Adds a standard command that runs an existing <see cref="ICommand"/> (a view model's).</summary>
    /// <exception cref="ArgumentException">A command with the same id was already added.</exception>
    public EditorCommand Add(StandardCommand command, ICommand target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var added = Add(command, () => target.Execute(null), () => target.CanExecute(null));
        target.CanExecuteChanged += (_, _) => added.RaiseCanExecuteChanged();
        return added;
    }

    /// <summary>Adds a command of the integrator's own; a standard id gets the standard shortcuts unless some are given.</summary>
    /// <exception cref="ArgumentException">A command with the same id was already added.</exception>
    public EditorCommand Add(
        string id,
        string title,
        string category,
        Action execute,
        Func<bool>? canExecute = null,
        string? iconKey = null,
        IReadOnlyList<KeyGesture>? gestures = null) =>
        Add(new EditorCommand(id, title, category, execute, canExecute, iconKey, gestures ?? StandardGestures.For(id, Platform), Platform));

    /// <summary>Adds a command.</summary>
    /// <exception cref="ArgumentException">A command with the same id was already added.</exception>
    public EditorCommand Add(EditorCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!byId.TryAdd(command.Id, command))
        {
            throw new ArgumentException("A command with the id '" + command.Id + "' is already registered.", nameof(command));
        }

        commands.Add(command);
        return command;
    }

    /// <summary>Gets the command with the id, or <see langword="null"/>.</summary>
    public EditorCommand? Find(string id) => byId.GetValueOrDefault(id);

    /// <summary>Tells every command's buttons and bindings to ask whether it can run again (after the editor's state changed).</summary>
    public void RefreshCanExecute()
    {
        foreach (var command in commands)
        {
            command.RaiseCanExecuteChanged();
        }
    }
}

namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia.Input;

/// <summary>
/// A command the user can run from a shortcut, the command palette or a button: an id, a title, a category, an icon,
/// its shortcuts, whether it can run now, and what it does. It is an <see cref="ICommand"/>, so a button can bind to it.
/// </summary>
public sealed class EditorCommand : ICommand
{
    private readonly Action execute;
    private readonly Func<bool>? canExecute;

    /// <summary>Creates a command.</summary>
    /// <param name="id">The command's unique id, such as <c>file.save</c>.</param>
    /// <param name="title">The title the palette shows.</param>
    /// <param name="category">The group the palette shows beside the title.</param>
    /// <param name="execute">What the command does.</param>
    /// <param name="canExecute">Whether it can run now; <see langword="null"/> for always.</param>
    /// <param name="iconKey">The key of its icon geometry (an application resource), or <see langword="null"/>.</param>
    /// <param name="gestures">Its shortcuts, the one to show first; <see langword="null"/> for none.</param>
    /// <param name="platform">The platform its shortcuts are shown for; <see langword="null"/> for the running one.</param>
    public EditorCommand(
        string id,
        string title,
        string category,
        Action execute,
        Func<bool>? canExecute = null,
        string? iconKey = null,
        IReadOnlyList<KeyGesture>? gestures = null,
        ShortcutPlatform? platform = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(execute);
        Id = id;
        Title = title;
        Category = category;
        this.execute = execute;
        this.canExecute = canExecute;
        IconKey = iconKey;
        Gestures = gestures ?? [];
        Platform = platform ?? ShortcutPlatform.Detect();
    }

    /// <inheritdoc/>
    public event EventHandler? CanExecuteChanged;

    /// <summary>Gets the command's unique id.</summary>
    public string Id { get; }

    /// <summary>Gets the title the palette shows.</summary>
    public string Title { get; }

    /// <summary>Gets the group the palette shows beside the title.</summary>
    public string Category { get; }

    /// <summary>Gets the key of the command's icon geometry, or <see langword="null"/>.</summary>
    public string? IconKey { get; }

    /// <summary>Gets the command's shortcuts; the first is the one shown.</summary>
    public IReadOnlyList<KeyGesture> Gestures { get; }

    /// <summary>Gets the platform the shortcuts are shown for.</summary>
    public ShortcutPlatform Platform { get; }

    /// <summary>Gets whether the palette lists the command (Dismiss is only a key).</summary>
    public bool ShowInPalette { get; init; } = true;

    /// <summary>Gets the first shortcut as text, such as <c>Ctrl+S</c>, or <see langword="null"/> when it has none.</summary>
    public string? GestureText => Gestures.Count == 0 ? null : Shell.GestureText.Format(Gestures[0], Platform);

    /// <summary>Gets whether the command can run now.</summary>
    public bool CanExecute() => canExecute?.Invoke() ?? true;

    /// <summary>Runs the command if it can run now.</summary>
    public void Execute()
    {
        if (CanExecute())
        {
            execute();
        }
    }

    /// <summary>Tells bound buttons and key bindings to ask <see cref="CanExecute()"/> again.</summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    bool ICommand.CanExecute(object? parameter) => CanExecute();

    void ICommand.Execute(object? parameter) => Execute();
}

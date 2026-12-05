namespace AmberIndex.Editor.Shell;

using System;
using System.Windows.Input;

/// <summary>A brief notification in a <see cref="ToastQueue"/>: its kind, its message and an optional action.</summary>
public sealed class Toast
{
    private readonly ToastQueue owner;
    private Action? action;

    internal Toast(ToastQueue owner, ToastKind kind, string message, string? actionText, Action? action, TimeSpan duration)
    {
        this.owner = owner;
        Kind = kind;
        Message = message;
        ActionText = actionText;
        this.action = action;
        Remaining = duration;
        DismissCommand = new DelegateCommand(Dismiss);
        ActionCommand = new DelegateCommand(RunAction);
    }

    /// <summary>Gets what the toast reports.</summary>
    public ToastKind Kind { get; }

    /// <summary>Gets the message.</summary>
    public string Message { get; }

    /// <summary>Gets the action button's text, or <see langword="null"/> when there is no action.</summary>
    public string? ActionText { get; }

    /// <summary>Gets whether the toast has an action button.</summary>
    public bool HasAction => ActionText is not null;

    /// <summary>Gets whether the toast was dismissed (by its timer, its close button, its action or a newer toast).</summary>
    public bool IsDismissed { get; internal set; }

    /// <summary>Gets whether this is a neutral notice.</summary>
    public bool IsInfo => Kind == ToastKind.Info;

    /// <summary>Gets whether this reports success.</summary>
    public bool IsSuccess => Kind == ToastKind.Success;

    /// <summary>Gets whether this is a warning.</summary>
    public bool IsWarning => Kind == ToastKind.Warning;

    /// <summary>Gets whether this is an error, which a screen reader announces at once.</summary>
    public bool IsError => Kind == ToastKind.Error;

    /// <summary>Gets the close button's command.</summary>
    public ICommand DismissCommand { get; }

    /// <summary>Gets the action button's command.</summary>
    public ICommand ActionCommand { get; }

    internal TimeSpan Remaining { get; set; }

    internal TimeSpan StartedAt { get; set; }

    internal IDisposable? Timer { get; set; }

    /// <summary>Closes the toast.</summary>
    public void Dismiss() => owner.Dismiss(this);

    /// <summary>Runs the action once and closes the toast.</summary>
    public void RunAction()
    {
        var run = action;
        action = null;
        Dismiss();
        run?.Invoke();
    }
}

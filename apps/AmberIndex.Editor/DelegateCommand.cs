namespace AmberIndex.Editor;

using System;
using System.Windows.Input;

/// <summary>An <see cref="ICommand"/> over delegates, for the view model's buttons; no reflection.</summary>
internal sealed class DelegateCommand(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
{
    public DelegateCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute)
    {
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            execute(parameter);
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

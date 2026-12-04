namespace AmberIndex.Editor;

using Avalonia.Controls;

/// <summary>
/// The desktop window around <see cref="MainView"/>; its DataContext is a <see cref="MainViewModel"/>. Closing it over
/// unsaved changes asks with the view's prompt, as the toolbar's Close does, and keeping the changes cancels the close.
/// </summary>
public sealed partial class MainWindow : Window
{
    private bool closeConfirmed;

    /// <summary>Creates the window; set <see cref="Avalonia.StyledElement.DataContext"/> to a <see cref="MainViewModel"/>.</summary>
    public MainWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // async void: an event handler; RequestCloseAsync reports every failure itself and never throws.
        if (closeConfirmed || DataContext is not MainViewModel viewModel || viewModel.Editor is { IsDirty: false, IsSaving: false })
        {
            return;
        }

        // Closing cannot wait for the answer (or the save), so this close is cancelled and, once the user discards, the window
        // closes again.
        e.Cancel = true;
        if (await viewModel.RequestCloseAsync())
        {
            closeConfirmed = true;
            Close();
        }
    }
}

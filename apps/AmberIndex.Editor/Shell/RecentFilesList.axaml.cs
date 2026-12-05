namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

/// <summary>
/// The welcome screen's recent files list over a <see cref="RecentFiles"/> model (<see cref="Bind"/>): a row per file
/// that still exists, most recent first; clicking a row raises <see cref="OpenRequested"/> (the host opens it through
/// <see cref="EditorShell.OpenRecentAsync"/>), and its remove button or Delete takes it off the list.
/// Hidden while the list is empty.
/// </summary>
public sealed partial class RecentFilesList : UserControl
{
    private RecentFiles? model;
    private Func<string, bool> exists = static _ => true;
    private IReadOnlyList<RecentFile> files = [];
    private bool refreshing;

    /// <summary>Creates the list, empty and hidden.</summary>
    public RecentFilesList()
    {
        OpenCommand = new DelegateCommand(parameter =>
        {
            if (parameter is RecentFile file)
            {
                OpenRequested?.Invoke(this, new RecentFileEventArgs(file.Path));
            }
        });
        RemoveCommand = new DelegateCommand(parameter =>
        {
            if (parameter is RecentFile file)
            {
                model?.Remove(file.Path);
            }
        });
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    /// <summary>Raised when the user picks a file to open.</summary>
    public event EventHandler<RecentFileEventArgs>? OpenRequested;

    /// <summary>Gets the files shown.</summary>
    public IReadOnlyList<RecentFile> Files => files;

    /// <summary>Gets the command a row runs: raises <see cref="OpenRequested"/> for its <see cref="RecentFile"/>.</summary>
    public ICommand OpenCommand { get; }

    /// <summary>Gets the command a row's remove button runs: takes its <see cref="RecentFile"/> off the list.</summary>
    public ICommand RemoveCommand { get; }

    /// <summary>Shows the model's files and follows its changes.</summary>
    /// <param name="recent">The recent files.</param>
    /// <param name="fileExists">Whether a file still exists (<c>File.Exists</c>); missing files are dropped from the list.</param>
    public void Bind(RecentFiles recent, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(recent);
        ArgumentNullException.ThrowIfNull(fileExists);
        if (model is not null)
        {
            model.Changed -= OnModelChanged;
        }

        model = recent;
        exists = fileExists;
        model.Changed += OnModelChanged;
        Refresh();
    }

    /// <summary>Checks again which files exist and shows the list (for example each time the welcome screen shows).</summary>
    public void Refresh()
    {
        if (refreshing)
        {
            return;
        }

        refreshing = true;
        try
        {
            files = model?.Visible(exists) ?? [];
        }
        finally
        {
            refreshing = false;
        }

        Rows.ItemsSource = files;
        IsVisible = files.Count > 0;
    }

    private void OnModelChanged(object? sender, EventArgs e) => Refresh();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete
            && e.KeyModifiers == KeyModifiers.None
            && (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is { Name: "OpenRecentButton", DataContext: RecentFile file })
        {
            RemoveCommand.Execute(file);
            e.Handled = true;
        }
    }
}

namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>
/// The alias picker: a search box over the tokens an alias may name (<see cref="Open"/> gives where they come from).
/// Typing narrows the list; Up and Down move the selection, Enter or a click picks (<see cref="Picked"/>), Escape clears
/// the search, then cancels.
/// It is hidden until opened and hides itself after a pick or a cancel.
/// </summary>
public sealed partial class AliasPicker : UserControl
{
    private Func<string?, IReadOnlyList<AliasCandidate>> source = static _ => [];
    private IReadOnlyList<AliasCandidate> candidates = [];

    /// <summary>Creates the picker, hidden.</summary>
    public AliasPicker()
    {
        InitializeComponent();
        IsVisible = false;
        SearchField.TextChanged += (_, _) => Search();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Results.ContainerPrepared += (_, e) =>
        {
            if (e.Container.DataContext is AliasCandidate candidate)
            {
                AutomationProperties.SetName(e.Container, candidate.AccessibleName);
            }
        };
        Results.AddHandler(PointerReleasedEvent, OnResultReleased, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Raised with the path of the token picked.</summary>
    public event EventHandler<string>? Picked;

    /// <summary>Raised when the picker closes without a pick.</summary>
    public event EventHandler? Cancelled;

    /// <summary>Gets or sets whether the picker hides itself after a pick or a cancel (the inspector's does; the add dialog's list stays).</summary>
    public bool ClosesOnPick { get; set; } = true;

    /// <summary>Gets or sets what the list says when no token can be named.</summary>
    public string EmptyMessage { get; set; } = "No token of this type to alias.";

    /// <summary>Gets the search box.</summary>
    public TextBox SearchBox => SearchField;

    /// <summary>Gets the tokens listed, best match first.</summary>
    public IReadOnlyList<AliasCandidate> Candidates => candidates;

    /// <summary>Shows the picker over the candidates <paramref name="from"/> returns for each search, with an empty search, and focuses the box.</summary>
    public void Open(Func<string?, IReadOnlyList<AliasCandidate>> from)
    {
        ArgumentNullException.ThrowIfNull(from);
        source = from;
        IsVisible = true;
        SearchBox.Text = string.Empty;
        Search();
        if (!SearchBox.Focus(NavigationMethod.Tab))
        {
            Dispatcher.UIThread.Post(() => SearchBox.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    /// <summary>Lists the candidates again (after the file changed) without moving the keyboard.</summary>
    public void Refresh(Func<string?, IReadOnlyList<AliasCandidate>> from)
    {
        source = from;
        Search();
    }

    /// <summary>Hides the picker without picking.</summary>
    public void Close()
    {
        if (!IsVisible)
        {
            return;
        }

        if (ClosesOnPick)
        {
            IsVisible = false;
        }

        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    private void Search()
    {
        candidates = source(SearchBox.Text);
        Results.ItemsSource = candidates;
        Results.SelectedIndex = candidates.Count > 0 ? 0 : -1;
        Results.IsVisible = candidates.Count > 0;
        EmptyText.Text = string.IsNullOrWhiteSpace(SearchBox.Text) ? EmptyMessage : "No token matches '" + SearchBox.Text!.Trim() + "'.";
        EmptyText.IsVisible = candidates.Count == 0;
    }

    private void Pick(AliasCandidate candidate)
    {
        if (ClosesOnPick)
        {
            IsVisible = false;
        }

        Picked?.Invoke(this, candidate.Path);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down when candidates.Count > 0:
                Results.SelectedIndex = (Results.SelectedIndex + 1) % candidates.Count;
                Results.ScrollIntoView(Results.SelectedIndex);
                break;
            case Key.Up when candidates.Count > 0:
                Results.SelectedIndex = (Results.SelectedIndex - 1 + candidates.Count) % candidates.Count;
                Results.ScrollIntoView(Results.SelectedIndex);
                break;
            case Key.Enter when Results.SelectedItem is AliasCandidate selected:
                Pick(selected);
                break;
            case Key.Escape when !string.IsNullOrEmpty(SearchBox.Text):
                // The first Escape clears the search; the next closes the picker (or what holds it).
                SearchBox.Text = string.Empty;
                break;
            case Key.Escape when ClosesOnPick:
                Close();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnResultReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: AliasCandidate candidate })
        {
            Pick(candidate);
        }
    }
}

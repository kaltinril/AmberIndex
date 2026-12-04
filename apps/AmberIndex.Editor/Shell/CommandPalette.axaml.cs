namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>
/// The command palette: an overlay that searches the registry's commands (<see cref="ShowCommands"/>) or the
/// integrator's items (<see cref="ShowItems"/>, such as Go to token), ranked by <see cref="PaletteModel"/>. Place it
/// over the whole view (the last child of the root grid, spanning every row); it is hidden until shown.
/// </summary>
/// <remarks>
/// The search box keeps the keyboard: Up and Down move the selection (wrapping), Page Up and Page Down move by a page,
/// Enter chooses, Escape or a click outside the card closes and gives the keyboard back to where it was. Rows that cannot
/// be chosen (a command that cannot run now) are shown dimmed after the others.
/// </remarks>
public sealed partial class CommandPalette : UserControl
{
    private const int PageSize = 8;

    private Action<PaletteItem>? choose;
    private IInputElement? focusBefore;

    /// <summary>Creates the palette, hidden.</summary>
    public CommandPalette()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Scrim.PointerPressed += (_, e) =>
        {
            Close();
            e.Handled = true;
        };
        Results.ContainerPrepared += OnContainerPrepared;
        Results.AddHandler(PointerReleasedEvent, OnResultReleased, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Raised after the palette closed, whether or not something was chosen.</summary>
    public event EventHandler? Closed;

    /// <summary>Gets whether the palette is shown.</summary>
    public bool IsOpen => IsVisible;

    /// <summary>Gets the search being shown, or <see langword="null"/> when closed.</summary>
    public PaletteModel? Model { get; private set; }

    /// <summary>Shows the registry's commands; choosing one runs it after the palette closed.</summary>
    public void ShowCommands(CommandRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var items = new List<PaletteItem>(registry.Commands.Count);
        foreach (var command in registry.Commands)
        {
            if (!command.ShowInPalette)
            {
                continue;
            }

            items.Add(new PaletteItem(command.Title, command.Category)
            {
                IconKey = command.IconKey,
                IsEnabled = command.CanExecute(),
                GestureParts = command.Gestures.Count > 0 ? GestureText.Parts(command.Gestures[0], command.Platform) : [],
                Tag = command,
            });
        }

        Show(items, "Type a command", "No matching commands", "to run", item => ((EditorCommand)item.Tag!).Execute());
    }

    /// <summary>Shows the integrator's items, such as every token for Go to token.</summary>
    /// <param name="items">The rows, in their own order (shown so while the search is empty).</param>
    /// <param name="placeholder">The search box's placeholder, such as "Go to a token by its path".</param>
    /// <param name="chosen">Called with the chosen item after the palette closed.</param>
    /// <param name="emptyText">What the palette says when nothing matches.</param>
    public void ShowItems(IReadOnlyList<PaletteItem> items, string placeholder, Action<PaletteItem> chosen, string emptyText = "No matches")
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(chosen);
        Show(items, placeholder, emptyText, "to go", chosen);
    }

    /// <summary>Closes the palette without choosing anything; the keyboard goes back to where it was.</summary>
    public void Close()
    {
        if (!IsVisible)
        {
            return;
        }

        if (Model is { } model)
        {
            model.PropertyChanged -= OnModelChanged;
        }

        IsVisible = false;
        Model = null;
        DataContext = null;
        Results.ItemsSource = null;
        choose = null;
        var restore = focusBefore;
        focusBefore = null;
        if (restore is Visual { IsEffectivelyVisible: true } visual && visual.IsAttachedToVisualTree())
        {
            restore.Focus();
        }

        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void Show(IReadOnlyList<PaletteItem> items, string placeholder, string emptyText, string chooseHint, Action<PaletteItem> chosen)
    {
        if (!IsVisible)
        {
            focusBefore = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        }
        else if (Model is { } previous)
        {
            previous.PropertyChanged -= OnModelChanged;
        }

        var model = new PaletteModel(items, key => this.FindResource(key) as Geometry);
        model.PropertyChanged += OnModelChanged;
        Model = model;
        choose = chosen;
        SearchBox.PlaceholderText = placeholder;
        EmptyText.Text = emptyText;
        ChooseHint.Text = chooseHint;
        DataContext = model;
        ShowResults(model);
        IsVisible = true;
        if (!SearchBox.Focus(NavigationMethod.Tab))
        {
            Dispatcher.UIThread.Post(() => SearchBox.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    private void Choose()
    {
        if (Model?.Choose() is not { } item || choose is not { } chosen)
        {
            return;
        }

        // Closed first, so the keyboard is back where it was before a command that moves it (Rename) runs.
        Close();
        chosen(item);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Model is not { } model || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                model.MoveSelection(1);
                break;
            case Key.Up:
                model.MoveSelection(-1);
                break;
            case Key.PageDown:
                model.MovePage(PageSize);
                break;
            case Key.PageUp:
                model.MovePage(-PageSize);
                break;
            case Key.Enter:
                Choose();
                break;
            case Key.Escape:
                Close();
                break;
            case Key.Tab:
                // The keyboard stays in the palette while it is open.
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // The list follows the model from here rather than through bindings: replacing a list's items clears its selection,
    // so the rows must be in place before the selection is set, in that order.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not PaletteModel model)
        {
            return;
        }

        if (e.PropertyName == nameof(PaletteModel.Results))
        {
            ShowResults(model);
        }
        else if (e.PropertyName == nameof(PaletteModel.SelectedIndex))
        {
            ShowSelection(model);
        }
    }

    private void ShowResults(PaletteModel model)
    {
        Results.ItemsSource = model.Results;
        var count = model.Results.Count;
        CountText.Text = count == 1 ? "1 result" : count.ToString(CultureInfo.CurrentCulture) + " results";
        ShowSelection(model);
    }

    private void ShowSelection(PaletteModel model)
    {
        Results.SelectedIndex = model.SelectedIndex;
        if (model.Selected is { } selected)
        {
            Results.ScrollIntoView(selected);
        }
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container.DataContext is not PaletteEntry entry)
        {
            return;
        }

        e.Container.Classes.Set("disabled", !entry.IsEnabled);
        var name = entry.HasDetail ? entry.Title + ", " + entry.Detail : entry.Title;
        if (entry.GestureParts.Count > 0)
        {
            name += ", " + string.Join(" ", entry.GestureParts);
        }

        if (!entry.IsEnabled)
        {
            name += ", unavailable";
        }

        AutomationProperties.SetName(e.Container, name);
    }

    private void OnResultReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left
            || Model is not { } model
            || (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: PaletteEntry entry })
        {
            return;
        }

        var index = IndexOf(model.Results, entry);
        if (index >= 0)
        {
            model.SelectedIndex = index;
            Choose();
        }
    }

    private static int IndexOf(IReadOnlyList<PaletteEntry> entries, PaletteEntry entry)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (ReferenceEquals(entries[i], entry))
            {
                return i;
            }
        }

        return -1;
    }
}

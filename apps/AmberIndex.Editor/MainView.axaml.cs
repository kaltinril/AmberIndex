namespace AmberIndex.Editor;

using System.ComponentModel;
using AmberIndex.Editor.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>
/// The token editor: a host-agnostic view (a UserControl, not a window) over a <see cref="MainViewModel"/>, so the
/// desktop window and the browser's single view show the same editor. It owns no file I/O; the view model's host does.
/// </summary>
public sealed partial class MainView : UserControl
{
    private MainViewModel? viewModel;

    // A chevron takes no focus, so pressing one leaves the keyboard nowhere; its toggle then puts it back on the selection.
    private bool focusTreeAfterRows;

    /// <summary>Creates the view; set <see cref="StyledElement.DataContext"/> to a <see cref="MainViewModel"/>.</summary>
    public MainView()
    {
        InitializeComponent();
        TokenTree.SelectionChanged += (_, _) => OnTreeSelectionChanged();
        TokenTree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        TokenTree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        ActualThemeVariantChanged += (_, _) => ShowThemeIcon();
    }

    /// <summary>Gets a tree row's indent for its depth.</summary>
    public static IValueConverter Indent { get; } = new FuncValueConverter<int, Thickness>(depth => new Thickness(depth * 18, 0, 0, 0));

    /// <summary>Gets the tree's font weight for a node: groups a little heavier than tokens.</summary>
    public static IValueConverter GroupWeight { get; } =
        new FuncValueConverter<bool, FontWeight>(isGroup => isGroup ? FontWeight.SemiBold : FontWeight.Normal);

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The icons are application resources, found once the view is in a window or a browser view.
        ShowThemeIcon();
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
        }

        viewModel = DataContext as MainViewModel;
        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The prompt takes the keyboard while it is shown, on its safe answer.
        if (e.PropertyName == nameof(MainViewModel.IsPromptOpen) && viewModel?.IsPromptOpen == true)
        {
            Dispatcher.UIThread.Post(() => KeepButton.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }

        // New rows replace the row that had the keyboard (after a chevron click, a collapse or an edit); the keyboard
        // returns to the selection. Focus anywhere else (a text box, a button) or nowhere is left alone.
        if (e.PropertyName == nameof(MainViewModel.TreeRows))
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
            if (focusTreeAfterRows || (focused is not null && (!focused.IsAttachedToVisualTree() || TokenTree.IsVisualAncestorOf(focused))))
            {
                FocusSelectedRow();
            }

            focusTreeAfterRows = false;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && viewModel is { IsPromptOpen: true } prompting)
        {
            prompting.KeepCommand.Execute(null);
            e.Handled = true;
        }
    }

    // The keys a tree takes, on the list that shows it: Right expands a group, Left collapses it or, on a token or a
    // collapsed group, selects the group above; Enter toggles a group.
    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (viewModel?.Editor.SelectedNode is not { } node || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Right when node is { IsGroup: true, IsExpanded: false }:
                node.IsExpanded = true;
                e.Handled = true;
                break;
            case Key.Left when node is { IsGroup: true, IsExpanded: true }:
                node.IsExpanded = false;
                e.Handled = true;
                break;
            case Key.Left when node.Parent is { } parent:
                viewModel.Editor.Select(parent.Path);
                e.Handled = true;
                break;
            case Key.Enter when node.IsGroup:
                node.IsExpanded = !node.IsExpanded;
                e.Handled = true;
                break;
        }

        if (e.Handled)
        {
            FocusSelectedRow();
        }
    }

    // A click on a group's row selects it (the list does) and toggles it, as the Gum editor's tree did. Only the row under
    // the pointer counts: a click on a chevron (which toggles by itself), a scroll bar or the empty space below the rows
    // toggles nothing. The press toggles, as the list selects on the press; the second press of a double click does not,
    // so a double click toggles once. The row takes the pointer, so a tap never reaches the list.
    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        focusTreeAfterRows = (e.Source as Visual)?.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null;
        if (e.ClickCount % 2 == 0
            || e.KeyModifiers != KeyModifiers.None
            || !e.GetCurrentPoint(TokenTree).Properties.IsLeftButtonPressed
            || e.Source is not Visual source
            || source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null
            || source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: TokenNodeViewModel { IsGroup: true } group } row
            || !ReferenceEquals(row.FindAncestorOfType<ListBox>(), TokenTree))
        {
            return;
        }

        group.IsExpanded = !group.IsExpanded;
    }

    // A list clears its selection when its rows are replaced or on Ctrl+click, while the details still show the selection,
    // so the list is given it back.
    private void OnTreeSelectionChanged()
    {
        if (TokenTree.SelectedItem is null && viewModel?.Editor.SelectedNode is { } node)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (TokenTree.SelectedItem is null && ReferenceEquals(viewModel?.Editor.SelectedNode, node))
                {
                    TokenTree.SelectedItem = node;
                }
            });
            return;
        }

        BringSelectionIntoView();
    }

    // A selection made by the editor (a jump from the problems list, an add or a rename) may be off screen.
    private void BringSelectionIntoView()
    {
        if (TokenTree.SelectedItem is { } item)
        {
            TokenTree.ScrollIntoView(item);
        }
    }

    // New rows replace the focused one, so the keyboard stays on the selection.
    private void FocusSelectedRow() => Dispatcher.UIThread.Post(
        () =>
        {
            if (TokenTree.SelectedItem is { } item && TokenTree.ContainerFromItem(item) is { } row)
            {
                row.Focus(NavigationMethod.Directional);
            }
        },
        DispatcherPriority.Loaded);

    private void OnThemeClicked(object? sender, RoutedEventArgs e)
    {
        // The window's (or the browser view's) top level, so popups and tooltips follow too.
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.RequestedThemeVariant = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        }
    }

    private void ShowThemeIcon()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        ThemeIcon.Data = this.FindResource(dark ? "Icon.Sun" : "Icon.Moon") as Geometry;
    }
}

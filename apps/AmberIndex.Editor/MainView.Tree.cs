namespace AmberIndex.Editor;

using System;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <content>
/// The token tree's keyboard and mouse: Right, Left and Enter on groups; a click on a group's row toggles it; inline
/// rename (F2, or a slow second click on a token's name); and dragging rows into groups.
/// </content>
public sealed partial class MainView
{
    private const double DragThreshold = 6;

    // A chevron takes no focus, so pressing one leaves the keyboard nowhere; its toggle then puts it back on the selection.
    private bool focusTreeAfterRows;

    private TokenNodeViewModel? selectedBeforePress;
    private TokenNodeViewModel? pressNode;
    private Point pressPoint;
    private bool pressToggles;
    private bool pressOnName;
    private bool dragging;
    private string? dropTarget;
    private ListBoxItem? dropRow;
    private ListBoxItem? dragRow;
    private IDisposable? slowClick;
    private TokenNodeViewModel? renaming;
    private TextBox? renameBox;
    private TextBlock? renameLabel;

    private void InitializeTree()
    {
        TokenTree.SelectionChanged += (_, _) => OnTreeSelectionChanged();
        TokenTree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        TokenTree.AddHandler(PointerPressedEvent, OnTreePreviewPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        TokenTree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        TokenTree.AddHandler(PointerMovedEvent, OnTreePointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        TokenTree.AddHandler(PointerReleasedEvent, OnTreePointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        TokenTree.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        // A row scrolled away (and its container reused) takes the typed name with it, so it is written, not dropped.
        TokenTree.ContainerClearing += (_, e) =>
        {
            if (renaming is not null && e.Container.DataContext == renaming)
            {
                EndInlineRename(commit: true, refocus: false);
            }
        };
    }

    private void OnTreeRowsReplaced()
    {
        // New rows replace the row that had the keyboard (after a chevron click, a collapse or an edit); the keyboard
        // returns to the selection. Focus anywhere else (a text box, a button) or nowhere is left alone.
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        if (focusTreeAfterRows || (focused is not null && (!focused.IsAttachedToVisualTree() || TokenTree.IsVisualAncestorOf(focused))))
        {
            FocusSelectedRowSoon();
        }

        focusTreeAfterRows = false;
    }

    private static bool InTextBox(object? source) => (source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not null;

    // The keys a tree takes, on the list that shows it: Right expands a group, Left collapses it or, on a token or a
    // collapsed group, selects the group above; Enter toggles a group. Keys typed into the inline rename are its own.
    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (viewModel?.Editor.SelectedNode is not { } node || e.KeyModifiers != KeyModifiers.None || InTextBox(e.Source))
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
            FocusSelectedRowSoon();
        }
    }

    // Before the list selects the row pressed: what was selected decides whether a click on a name starts a rename.
    private void OnTreePreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        selectedBeforePress = viewModel?.Editor.SelectedNode;
        slowClick?.Dispose();
        slowClick = null;
    }

    // A press on a row may become a click (a group's row toggles, as the Gum editor's tree did, once per double click), a
    // slow second click on a selected token's name (rename) or a drag (move). A click on a chevron (which toggles by
    // itself), a scroll bar or the empty space below the rows is none of them.
    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        focusTreeAfterRows = (e.Source as Visual)?.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null;
        pressNode = null;
        pressToggles = false;
        if (e.KeyModifiers != KeyModifiers.None
            || !e.GetCurrentPoint(TokenTree).Properties.IsLeftButtonPressed
            || e.Source is not Visual source
            || InTextBox(source)
            || source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null
            || source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: TokenNodeViewModel node } row
            || !ReferenceEquals(row.FindAncestorOfType<ListBox>(), TokenTree))
        {
            return;
        }

        pressNode = node;
        pressPoint = e.GetPosition(TokenTree);
        pressToggles = node.IsGroup && e.ClickCount % 2 == 1;
        pressOnName = e.ClickCount == 1 && source is TextBlock { Name: "NodeName" } && ReferenceEquals(selectedBeforePress, node);
        dragRow = row;
    }

    private void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (pressNode is not { } node || viewModel is null || !e.GetCurrentPoint(TokenTree).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var point = e.GetPosition(TokenTree);
        if (!dragging)
        {
            var moved = point - pressPoint;
            if (Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold || node.IsInherited)
            {
                return;
            }

            dragging = true;
            e.Pointer.Capture(TokenTree);
            dragRow?.Classes.Add("dragging");
        }

        ShowDropTarget(node, point);
        e.Handled = true;
    }

    private void OnTreePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var node = pressNode;
        pressNode = null;
        if (dragging)
        {
            var target = dropTarget;
            e.Pointer.Capture(null);
            EndDrag();
            e.Handled = true;
            if (target is not null && node is not null && viewModel is { } vm && vm.Editor.Select(node.Path))
            {
                _ = MoveSelectedAsync(vm, target);
            }

            return;
        }

        if (node is null || e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        if (pressToggles)
        {
            node.IsExpanded = !node.IsExpanded;
        }
        else if (pressOnName && !node.IsGroup && !node.IsInherited)
        {
            // A second, slow click on the selected token's name renames it, as a file browser does; a double click (the
            // next press comes sooner) cancels it.
            var delay = Application.Current?.PlatformSettings?.GetDoubleTapTime(PointerType.Mouse) ?? TimeSpan.FromMilliseconds(500);
            slowClick = DispatcherTimer.RunOnce(
                () =>
                {
                    slowClick = null;
                    if (ReferenceEquals(viewModel?.Editor.SelectedNode, node))
                    {
                        BeginRename();
                    }
                },
                delay);
        }
    }

    // The group a row dropped here goes into: the group row under the pointer, the group holding the token row under it,
    // or the top level below the rows. Into itself, inside itself or where it already is, it goes nowhere.
    private void ShowDropTarget(TokenNodeViewModel dragged, Point point)
    {
        var hit = TokenTree.InputHitTest(point) as Visual;
        var row = hit?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        var over = row?.DataContext as TokenNodeViewModel;
        var target = over is null ? string.Empty : over.IsGroup ? over.Path : over.Parent?.Path ?? string.Empty;
        var targetRow = over is null ? null : over.IsGroup ? row : over.Parent is { } parent ? TokenTree.ContainerFromItem(parent) as ListBoxItem : null;
        var valid = target != (dragged.Parent?.Path ?? string.Empty)
            && target != dragged.Path
            && !target.StartsWith(dragged.Path + ".", StringComparison.Ordinal);

        SetDropRow(valid ? targetRow : null);
        dropTarget = valid ? target : null;
        DropIndicatorText.Text = !valid ? "Already here" : target.Length == 0 ? "Move to the top level" : "Move into " + target;
        DropIndicator.Opacity = valid ? 1 : 0.6;
        DropIndicator.Margin = new Thickness(Math.Max(0, point.X + 14), Math.Max(0, point.Y + 10), 0, 0);
        DropIndicator.IsVisible = true;
    }

    private void SetDropRow(ListBoxItem? row)
    {
        if (ReferenceEquals(row, dropRow))
        {
            return;
        }

        dropRow?.Classes.Remove("dropTarget");
        dropRow = row;
        dropRow?.Classes.Add("dropTarget");
    }

    private void EndDrag()
    {
        if (!dragging)
        {
            return;
        }

        dragging = false;
        dropTarget = null;
        SetDropRow(null);
        dragRow?.Classes.Remove("dragging");
        dragRow = null;
        DropIndicator.IsVisible = false;
    }

    // Renames the selection in place: a box over its name in the tree; Enter or leaving the box commits, Escape cancels.
    // With the row off screen (or the tree hidden), the inspector's name box takes the keyboard instead.
    private void BeginRename()
    {
        if (viewModel?.Editor.SelectedNode is not { IsInherited: false } node)
        {
            return;
        }

        EndInlineRename(commit: false, refocus: false);
        TokenTree.ScrollIntoView(node);
        TokenTree.UpdateLayout();
        if (TokenTree.ContainerFromItem(node) is not { } row
            || FindNamed<TextBox>(row, "InlineRename") is not { } box
            || FindNamed<TextBlock>(row, "NodeName") is not { } label)
        {
            Inspector.FindControl<TextBox>("RenameBox")?.Focus(NavigationMethod.Tab);
            return;
        }

        renaming = node;
        renameBox = box;
        renameLabel = label;
        box.Text = node.Name;
        label.IsVisible = false;
        box.IsVisible = true;
        box.KeyDown += OnInlineRenameKeyDown;
        box.LostFocus += OnInlineRenameLostFocus;
        box.Focus(NavigationMethod.Tab);
        box.SelectAll();
    }

    private static T? FindNamed<T>(Visual root, string name)
        where T : Control
    {
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is T control && control.Name == name)
            {
                return control;
            }
        }

        return null;
    }

    private void OnInlineRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            EndInlineRename(commit: true, refocus: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            EndInlineRename(commit: false, refocus: true);
            e.Handled = true;
        }
    }

    // Leaving the box for the search box or the inspector keeps the keyboard where the user put it.
    private void OnInlineRenameLostFocus(object? sender, RoutedEventArgs e) => EndInlineRename(commit: true, refocus: false);

    private void EndInlineRename(bool commit, bool refocus)
    {
        if (renaming is not { } node || renameBox is not { } box)
        {
            return;
        }

        renaming = null;
        renameBox = null;
        box.KeyDown -= OnInlineRenameKeyDown;
        box.LostFocus -= OnInlineRenameLostFocus;
        var text = box.Text ?? string.Empty;
        box.IsVisible = false;
        if (renameLabel is not null)
        {
            renameLabel.IsVisible = true;
            renameLabel = null;
        }

        if (commit && text != node.Name && viewModel is { } vm)
        {
            // After the event that ended it: leaving the box by clicking another row must not replace the rows mid-click.
            var path = node.Path;
            Dispatcher.UIThread.Post(() => _ = vm.RenameAtAsync(path, text));
        }

        if (refocus)
        {
            FocusSelectedRowSoon();
        }
    }

    // A list clears its selection when its rows are replaced or on Ctrl+click, while the inspector still shows the
    // selection, so the list is given it back.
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

        // A selection made by the editor (a jump from the problems list, an add or a rename) may be off screen.
        if (TokenTree.SelectedItem is { } item)
        {
            TokenTree.ScrollIntoView(item);
        }
    }

    // The move may wait for the prompt's answer; the keyboard goes back to the selection either way.
    private async Task MoveSelectedAsync(MainViewModel vm, string target)
    {
        await vm.MoveSelectedAsync(target);
        FocusSelectedRowSoon();
    }

    // New rows replace the focused one, so the keyboard stays on the selection.
    private void FocusSelectedRow()
    {
        if (TokenTree.SelectedItem is { } item && TokenTree.ContainerFromItem(item) is { } row)
        {
            row.Focus(NavigationMethod.Directional);
        }
    }
}

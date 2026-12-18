namespace AmberIndex.Editor;

using System;
using System.ComponentModel;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.ValueEditors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>
/// The token editor: a host-agnostic view (a UserControl, not a window) over a <see cref="MainViewModel"/>, so the
/// desktop window and the browser's single view show the same editor. It owns no file I/O; the view model's host does.
/// It reads the head's <see cref="EditorShell"/> (settings, shortcuts, recent files) once attached, and works without
/// one (tests, snapshots) over settings held in memory.
/// </summary>
public sealed partial class MainView : UserControl
{
    private const double DefaultTreeWidth = 300;
    private const double DefaultProblemsHeight = 140;
    private const double MinProblemsHeight = 80;
    private const double MinPanesHeight = 200;

    private MainViewModel? viewModel;
    private EditorShell? shell;
    private IDisposable? shortcuts;
    private double problemsHeight = DefaultProblemsHeight;
    private bool escapeTakenNearer;

    /// <summary>Creates the view; set <see cref="StyledElement.DataContext"/> to a <see cref="MainViewModel"/>.</summary>
    public MainView()
    {
        InitializeComponent();
        InitializeTree();
        AddHandler(PointerPressedEvent, OnPointerPressedAnywhere, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
        ActualThemeVariantChanged += (_, _) => ShowThemeIcon();
        TreeSplitter.DragCompleted += (_, _) => RememberTreeWidth();
        Panes.SizeChanged += (_, _) => ClampPanes();
        Workspace.SizeChanged += (_, _) => ClampPanes();
        ProblemsSplitter.DragCompleted += (_, _) => RememberProblemsHeight();
        RecentFiles.OpenRequested += async (_, e) => await OpenRecentAsync(e.Path);
    }

    /// <summary>Gets a tree row's indent for its depth.</summary>
    public static IValueConverter Indent { get; } = new FuncValueConverter<int, Thickness>(depth => new Thickness(depth * 16, 0, 0, 0));

    /// <summary>Gets the tree's font weight for a node: groups a little heavier than tokens.</summary>
    public static IValueConverter GroupWeight { get; } =
        new FuncValueConverter<bool, FontWeight>(isGroup => isGroup ? FontWeight.SemiBold : FontWeight.Normal);

    /// <summary>Gets the editor's commands (every standard command and the editor's own), once the view is attached.</summary>
    public CommandRegistry? Commands { get; private set; }

    private EditorSettings Settings => (shell ??= Fallback()).Settings;

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The icons are application resources, found once the view is in a window or a browser view.
        ShowThemeIcon();
        shell = EditorShell.GetShell(this) ?? Fallback();
        ColorEditor.ByteChannels = Settings.ColorChannelsAsBytes;
        ColorEditor.ByteChannelsChanged -= OnByteChannelsChanged;
        ColorEditor.ByteChannelsChanged += OnByteChannelsChanged;
        ApplyLayout();
        BindRecentFiles();
        if (Commands is null)
        {
            Commands = BuildCommands(shell);
            ApplyCommandTips(Commands);
        }

        if (TopLevel.GetTopLevel(this) is { } topLevel)
        {
            shortcuts?.Dispose();
            shortcuts = ShortcutInstaller.Install(topLevel, Commands);
            UseClipboardOf(topLevel);
        }

        UpdateHistoryTips();
        Dispatcher.UIThread.Post(TakeKeyboardIfUnclaimed, DispatcherPriority.Loaded);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        shortcuts?.Dispose();
        shortcuts = null;
        ColorEditor.ByteChannelsChanged -= OnByteChannelsChanged;
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
            viewModel.Editor.PropertyChanged -= OnEditorChanged;
        }

        viewModel = DataContext as MainViewModel;
        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnViewModelChanged;
            viewModel.Editor.PropertyChanged += OnEditorChanged;
            Toasts.Queue = viewModel.Toasts;
            if (TopLevel.GetTopLevel(this) is { } topLevel)
            {
                UseClipboardOf(topLevel);
            }
        }

        ApplyProblemsRow();
        UpdateHistoryTips();
    }

    private void UseClipboardOf(TopLevel topLevel)
    {
        if (viewModel is { ClipboardWriter: null } vm)
        {
            vm.ClipboardWriter = text => topLevel.Clipboard is { } clipboard ? clipboard.SetTextAsync(text) : Task.CompletedTask;
        }
    }

    private void OnByteChannelsChanged(object? sender, EventArgs e)
    {
        Settings.ColorChannelsAsBytes = ColorEditor.ByteChannels;
        Settings.Save();
    }

    private static EditorShell Fallback() => new(new EditorSettings(new InMemorySettingsStore()), ShortcutPlatform.Detect());

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            // The prompt takes the keyboard while it is shown: on its safe answer, or on Apply for one that loses nothing.
            // Answered, the keyboard goes back to the selection.
            case nameof(MainViewModel.IsPromptOpen) when viewModel?.IsPromptOpen == true:
                var answer = viewModel.PromptIsDestructive ? KeepButton : DiscardButton;
                Dispatcher.UIThread.Post(() => answer.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
                break;
            case nameof(MainViewModel.IsPromptOpen):
                Dispatcher.UIThread.Post(ReturnKeyboardFromPrompt, DispatcherPriority.Loaded);
                break;
            case nameof(MainViewModel.TreeRows):
                OnTreeRowsReplaced();
                break;
            case nameof(MainViewModel.ProblemsExpanded):
                ApplyProblemsRow();
                if (viewModel is not null && Settings.ProblemsOpen != viewModel.ProblemsExpanded)
                {
                    Settings.ProblemsOpen = viewModel.ProblemsExpanded;
                    Settings.Save();
                }

                break;
            case nameof(MainViewModel.HasNoFile) when viewModel?.HasNoFile == true:
                RecentFiles.Refresh();
                break;
            case nameof(MainViewModel.IsAddOpen) when viewModel?.IsAddOpen == false:
                Dispatcher.UIThread.Post(FocusSelectedRow, DispatcherPriority.Loaded);
                break;
        }
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EditorViewModel.UndoDescription) or nameof(EditorViewModel.RedoDescription):
                UpdateHistoryTips();
                break;
            case nameof(EditorViewModel.VisibleNodes) or nameof(EditorViewModel.IsFilterActive):
                NoMatchesText.IsVisible = viewModel?.Editor is { IsFilterActive: true, VisibleNodes.Count: 0 };
                break;
            case nameof(EditorViewModel.SelectedNode) or nameof(EditorViewModel.Document) or nameof(EditorViewModel.CanUndo) or nameof(EditorViewModel.CanRedo)
                or nameof(EditorViewModel.IsSaving) or nameof(EditorViewModel.Layers) or nameof(EditorViewModel.ActiveLayer):
                Commands?.RefreshCanExecute();
                UpdateStackTips();
                break;
        }
    }

    // The toolbar's tooltips name each command's shortcut as this platform writes it.
    private void ApplyCommandTips(CommandRegistry registry)
    {
        (Control Button, StandardCommand Command, string Tip)[] tips =
        [
            (NewButton, StandardCommand.New, "New file"),
            (OpenButton, StandardCommand.Open, "Open a token file"),
            (SaveAsButton, StandardCommand.SaveAs, "Save as"),
            (SaveButton, StandardCommand.Save, "Save the file in place; a backup is kept while it is written"),
            (CloseButton, StandardCommand.Close, "Close the file"),
            (PaletteButton, StandardCommand.CommandPalette, "Command palette"),
        ];
        foreach (var (button, command, tip) in tips)
        {
            var gesture = registry.Find(command.Id)?.GestureText;
            ToolTip.SetTip(button, gesture is null ? tip : tip + " (" + gesture + ")");
        }

        var find = registry.Find(StandardCommand.Find.Id)?.GestureText;
        SearchBox.PlaceholderText = find is null ? "Search tokens" : "Search tokens (" + find + ")";
    }

    // With a stack, Close and Save act on every layer, and the tooltips say so.
    private void UpdateStackTips()
    {
        var stack = viewModel?.Editor.IsStack == true;
        var close = Commands?.Find(StandardCommand.Close.Id)?.GestureText;
        var save = Commands?.Find(StandardCommand.Save.Id)?.GestureText;
        ToolTip.SetTip(CloseButton, (stack ? "Close every layer" : "Close the file") + (close is null ? string.Empty : " (" + close + ")"));
        ToolTip.SetTip(SaveButton, (stack ? "Save every layer with unsaved changes, each in place" : "Save the file in place")
            + (save is null ? string.Empty : " (" + save + ")") + "; a backup is kept while it is written");
    }

    private void UpdateHistoryTips()
    {
        var undo = Commands?.Find(StandardCommand.Undo.Id)?.GestureText;
        var redo = Commands?.Find(StandardCommand.Redo.Id)?.GestureText;
        ToolTip.SetTip(UndoButton, (viewModel?.Editor.UndoDescription ?? "Undo") + (undo is null ? string.Empty : " (" + undo + ")"));
        ToolTip.SetTip(RedoButton, (viewModel?.Editor.RedoDescription ?? "Redo") + (redo is null ? string.Empty : " (" + redo + ")"));
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        // Seen before the key reaches the list or search that takes it, so Dismiss leaves this Escape to them.
        escapeTakenNearer = e.Key == Key.Escape && PopupHasKeyboard();
        if (e.Key == Key.Escape && viewModel is { IsPromptOpen: true } prompting)
        {
            prompting.KeepCommand.Execute(null);
            e.Handled = true;
        }
        // Enter on a focused answer is that answer (the button takes it); anywhere else, Enter applies a prompt that loses
        // nothing. A destructive prompt is answered only by its buttons.
        else if (e.Key == Key.Enter && viewModel is { IsPromptOpen: true, PromptIsDestructive: false } applying && !PromptAnswerHasKeyboard())
        {
            applying.DiscardCommand.Execute(null);
            e.Handled = true;
        }
    }

    private bool PromptAnswerHasKeyboard() =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused
        && (ReferenceEquals(focused, KeepButton) || ReferenceEquals(focused, DiscardButton));

    // Escape closes what is open, the innermost first: the palette and the add dialog close themselves; then the alias
    // picker, the inline rename, and last the search and filters.
    private void Dismiss()
    {
        if (viewModel is null)
        {
            return;
        }

        if (viewModel.IsPromptOpen)
        {
            viewModel.KeepCommand.Execute(null);
        }
        else if (Palette.IsOpen)
        {
            Palette.Close();
        }
        else if (viewModel.IsAddOpen)
        {
            viewModel.CloseAdd();
        }
        else if (Inspector.FindControl<AliasPicker>("InspectorAliasPicker") is { IsVisible: true } picker)
        {
            picker.Close();
        }
        else if (renaming is not null)
        {
            EndInlineRename(commit: false, refocus: true);
        }
        else if (FilterDismissable())
        {
            viewModel.Editor.ClearFilter();
        }
    }

    // Escape is taken only when there is something to close and nothing nearer takes it: an open drop-down list, or an
    // alias search with text in it, closes or clears first, and a text box's own Escape (putting back what the file says)
    // still reaches it.
    private bool CanDismiss()
    {
        if (viewModel is not { } vm || escapeTakenNearer || PopupHasKeyboard())
        {
            return false;
        }

        return vm.IsPromptOpen || Palette.IsOpen || vm.IsAddOpen || renaming is not null
            || Inspector.FindControl<AliasPicker>("InspectorAliasPicker") is { IsVisible: true } || FilterDismissable();
    }

    private bool PopupHasKeyboard()
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        // Logical ancestors: a drop-down's items and a flyout's content sit in a popup layer, outside their owner visually.
        return focused is not null
            && (TopLevel.GetTopLevel(focused) is Avalonia.Controls.Primitives.PopupRoot
                || focused.FindLogicalAncestorOfType<Avalonia.Controls.Primitives.Popup>() is not null
                || focused.FindLogicalAncestorOfType<ComboBox>(includeSelf: true) is { IsDropDownOpen: true }
                || focused.FindAncestorOfType<AliasPicker>() is { } picker && !string.IsNullOrEmpty(picker.SearchBox.Text));
    }

    // While the prompt, the add dialog or the palette is open, the editing shortcuts behind it do nothing.
    private bool IsModal => viewModel is { } vm && (vm.IsPromptOpen || vm.IsAddOpen || Palette.IsOpen);

    // The search clears on Escape from the search box or the tree, not from the inspector's fields.
    private bool FilterDismissable()
    {
        if (viewModel?.Editor.IsFilterActive != true)
        {
            return false;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        return focused is null || ReferenceEquals(focused, KeyboardHome) || ReferenceEquals(focused, SearchBox) || SearchBox.IsVisualAncestorOf(focused)
            || TokenTree.IsVisualAncestorOf(focused);
    }

    // A browser page sends keys to the editor only while its element has the keyboard, which the browser head gives it each
    // time a control inside gets focus; until then every shortcut is lost. So the keyboard goes to its resting place when
    // the view first shows, and again (raising GotFocus anew) when a click lands where no control takes it while it rests
    // there or nowhere; a control that has it, such as a text box clicked first, keeps it.
    private void TakeKeyboardIfUnclaimed()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager is not { } focus)
        {
            return;
        }

        var focused = focus.GetFocusedElement() as Visual;
        if (ReferenceEquals(focused, KeyboardHome))
        {
            focus.Focus(null);
        }
        else if (focused?.IsAttachedToVisualTree() == true)
        {
            return;
        }

        KeyboardHome.Focus();
    }

    private void OnPointerPressedAnywhere(object? sender, PointerPressedEventArgs e) => TakeKeyboardIfUnclaimed();

    // The prompt's buttons hide with it; the keyboard they had goes to the selection, else to its resting place.
    private void ReturnKeyboardFromPrompt()
    {
        if (viewModel?.IsPromptOpen == true || TopLevel.GetTopLevel(this)?.FocusManager is not { } focus
            || focus.GetFocusedElement() is Visual focused && focused.IsAttachedToVisualTree() && !PromptOverlay.IsVisualAncestorOf(focused))
        {
            return;
        }

        FocusSelectedRow();
        if (focus.GetFocusedElement() is not Visual now || PromptOverlay.IsVisualAncestorOf(now))
        {
            KeyboardHome.Focus();
        }
    }

    private void OnThemeClicked(object? sender, RoutedEventArgs e) => ToggleTheme();

    private void ToggleTheme()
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

    // The pane sizes and whether the problems panel is open come from the settings.
    private void ApplyLayout()
    {
        var settings = Settings;
        Panes.ColumnDefinitions[0].Width = new GridLength(Math.Max(TreePane.MinWidth, settings.TreePaneWidth ?? DefaultTreeWidth));
        problemsHeight = Math.Max(MinProblemsHeight, settings.ProblemsPaneHeight ?? DefaultProblemsHeight);
        if (viewModel is not null)
        {
            viewModel.ProblemsExpanded = settings.ProblemsOpen;
        }

        ApplyProblemsRow();
    }

    // Open, the problems row has a height the splitter changes; closed, only its header shows.
    private void ApplyProblemsRow()
    {
        var open = viewModel?.ProblemsExpanded ?? true;
        ProblemsSplitter.IsVisible = open;
        Workspace.RowDefinitions[2].Height = open ? new GridLength(problemsHeight) : GridLength.Auto;
        Workspace.RowDefinitions[2].MinHeight = open ? MinProblemsHeight : 0;
    }

    // A saved size larger than the window (a smaller screen, a damaged settings file) is held to what leaves the inspector
    // and the tree their minimum room.
    private void ClampPanes()
    {
        var tree = Panes.ColumnDefinitions[0];
        var maxTree = Math.Max(TreePane.MinWidth, Panes.Bounds.Width - Inspector.MinWidth - TreeSplitter.Bounds.Width);
        if (Panes.Bounds.Width > 0 && tree.Width.IsAbsolute && tree.Width.Value > maxTree)
        {
            tree.Width = new GridLength(maxTree);
        }

        var problems = Workspace.RowDefinitions[2];
        var maxProblems = Math.Max(MinProblemsHeight, Workspace.Bounds.Height - MinPanesHeight - ProblemsSplitter.Bounds.Height);
        if (Workspace.Bounds.Height > 0 && problems.Height.IsAbsolute && problems.Height.Value > maxProblems)
        {
            problems.Height = new GridLength(maxProblems);
        }
    }

    private void RememberTreeWidth()
    {
        Settings.TreePaneWidth = Math.Round(Panes.ColumnDefinitions[0].ActualWidth);
        Settings.Save();
    }

    private void RememberProblemsHeight()
    {
        problemsHeight = Math.Round(Workspace.RowDefinitions[2].ActualHeight);
        Settings.ProblemsPaneHeight = problemsHeight;
        Settings.Save();
    }

    private void BindRecentFiles()
    {
        if (shell is { HasRecentFiles: true } withRecent)
        {
            RecentFiles.Bind(withRecent.Settings.RecentFiles, withRecent.FileExists);
        }
        else
        {
            RecentFiles.IsVisible = false;
        }
    }

    private Task<bool> OpenRecentAsync(string path) => shell?.OpenRecentAsync(path) ?? Task.FromResult(false);

    private static bool HasFiles(DragEventArgs e) => e.DataTransfer.Contains(DataFormat.File);

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (HasFiles(e) && viewModel is { IsPromptOpen: false })
        {
            e.DragEffects = DragDropEffects.Copy;
            DropOverlay.IsVisible = true;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = HasFiles(e) && viewModel is { IsPromptOpen: false } ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDragLeave(object? sender, DragEventArgs e) => DropOverlay.IsVisible = false;

    // A dropped token file opens through the same open the toolbar runs, so unsaved changes are asked about first.
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;
        if (viewModel is not { IsPromptOpen: false } || e.DataTransfer.TryGetFiles() is not [var first, ..])
        {
            return;
        }

        e.Handled = true;
        await OpenDroppedAsync(first.TryGetLocalPath(), first);
    }

    /// <summary>
    /// Opens a dropped token file: by its local path through the head's open (the desktop), else through the head's own
    /// way to read it (the browser), asking first about unsaved changes either way.
    /// </summary>
    /// <param name="localPath">The file's path on this machine, or <see langword="null"/>.</param>
    /// <param name="item">The dropped file, or <see langword="null"/>.</param>
    internal async Task OpenDroppedAsync(string? localPath, IStorageItem? item)
    {
        try
        {
            if (localPath is not null && shell is { HasRecentFiles: true })
            {
                await OpenRecentAsync(localPath);
            }
            else if (item is not null && shell?.OpenDroppedAsync is { } openDropped)
            {
                await openDropped(item);
            }
            else
            {
                viewModel?.Toasts.Show(ToastKind.Warning, "Use Open to choose the file; this editor cannot open a dropped file here.");
            }
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or InsufficientExecutionStackException))
        {
            viewModel?.Toasts.Show(ToastKind.Error, "Could not open the dropped file: " + exception.Message);
        }
    }

    private void OnPaletteClicked(object? sender, RoutedEventArgs e) => ShowPalette();

    private void OnAddClicked(object? sender, RoutedEventArgs e) => viewModel?.OpenAdd(group: false, parentPath: null);

    private void OnExpandAllClicked(object? sender, RoutedEventArgs e) => viewModel?.Editor.ExpandAll();

    private void OnCollapseAllClicked(object? sender, RoutedEventArgs e) => viewModel?.Editor.CollapseAll();

    private void OnClearFilterClicked(object? sender, RoutedEventArgs e) => viewModel?.Editor.ClearFilter();
}

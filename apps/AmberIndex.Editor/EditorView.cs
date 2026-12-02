namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using Gum;
using Gum.DataTypes;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Themes.DarkPro;
using Gum.Wireframe;
using Microsoft.Xna.Framework;

/// <summary>
/// The editor's Gum view over an <see cref="EditorViewModel"/>: the file line, the token tree, the details pane with the
/// value editor, and the errors pane, laid out in code on the main screen.
/// </summary>
/// <remarks>
/// A view model change only marks what to redraw, and <see cref="Refresh"/> redraws it once per frame, so a click handler
/// never replaces the list it was raised from and an edit's many property changes cost one redraw.
/// </remarks>
internal sealed class EditorView : IUserPrompt
{
    public const int LayoutWidth = 1280;
    public const int LayoutHeight = 800;

    /// <summary>Gets the window's background: the Dark Pro theme's app background.</summary>
    public static Color WindowBackground => DarkProStyling.ActiveStyle.Colors.Background;

    private const float Margin = 8;
    private const float LineHeight = 24;
    private const float TreeWidth = 440;

    // The tree draws as many rows as fit (RowWindow).
    private const float TreeRowHeight = EditorVisuals.RowHeight;
    private const float TitleHeight = 22;
    private const float ScrollBarWidth = 24;
    private const float ErrorsHeight = 180;
    private const float ValueBoxHeight = 32;
    private const float ApplyWidth = 100;
    private const float PromptWidth = 520;
    private const float PanePadding = 12;
    private const float AddNameWidth = 200;
    private const float AddTypeWidth = 180;
    private const string NoFile = "No token file open. Choose New to start one or Open to pick one.";

    private readonly EditorViewModel editor;
    private readonly Label fileLabel;
    private readonly ListBox tree;
    private readonly ScrollBar treeScroll;
    private readonly int treePage;
    private readonly ContainerRuntime detailsRows;
    private readonly float detailsWidth;
    private readonly List<GraphicalUiElement> detailsShown = [];

    // Which row each list item shows: BindingContext would do it, but setting it is not trim-safe.
    private readonly Dictionary<ListBoxItem, TreeRow> pageRows = [];
    private readonly List<TreeRow> pageList = [];
    private List<TreeRow>? shownRows;
    private int shownFirst = -1;
    private readonly Dictionary<ListBoxItem, TokenError> problemRows = [];
    private readonly Label valueLabel;
    private readonly TextBox valueBox;
    private readonly Button applyButton;
    private readonly Button saveButton;
    private readonly Button saveAsButton;
    private readonly Button newButton;
    private readonly Button openButton;
    private readonly Button closeButton;
    private readonly RectangleRuntime promptCard;
    private readonly Label promptLabel;
    private readonly Button discardButton;
    private readonly Button keepButton;
    private TaskCompletionSource<bool>? pendingPrompt;
    private readonly Label messageLabel;
    private readonly TextBox renameBox;
    private readonly Button renameButton;
    private readonly Button deleteButton;
    private readonly Label addLabel;
    private readonly TextBox addNameBox;
    private readonly TextBox addTypeBox;
    private readonly TextBox addValueBox;
    private readonly TextBox addDescriptionBox;
    private readonly Button addTokenButton;
    private readonly Button addGroupButton;
    private readonly TextRuntime errorsLabel;
    private readonly ListBox errorList;
    private List<TreeRow> treeRows = [];
    private TreeRow? selectedRow;
    private int firstRow;
    private bool pageStale;
    private string? openProblem;
    private string? saveNote;
    private bool fileStale = true;
    private bool treeStale = true;
    private bool selectionStale = true;
    private bool detailsStale = true;
    private bool editStale = true;
    private bool errorsStale = true;
    private bool showingSelection;

    public EditorView(FrameworkElement screen, IFileAccess fileAccess)
    {
        const float TitleTop = Margin + LineHeight + Margin;
        const float PaneTop = TitleTop + TitleHeight;
        const float PaneHeight = LayoutHeight - PaneTop - ErrorsHeight - (2 * Margin);
        const float DetailsLeft = (2 * Margin) + TreeWidth;
        const float DetailsWidth = LayoutWidth - DetailsLeft - Margin;
        const float DetailsInnerWidth = DetailsWidth - (2 * PanePadding);
        const float ErrorsTop = LayoutHeight - ErrorsHeight - Margin;
        detailsWidth = DetailsInnerWidth;

        fileLabel = AddLabel(screen, Margin, Margin, LayoutWidth - (6 * Margin) - (5 * ApplyWidth));
        newButton = new Button { Text = "New" };
        Place(screen, newButton, LayoutWidth - (5 * Margin) - (5 * ApplyWidth), Margin, ApplyWidth, LineHeight + 4);
        openButton = new Button { Text = "Open..." };
        Place(screen, openButton, LayoutWidth - (4 * Margin) - (4 * ApplyWidth), Margin, ApplyWidth, LineHeight + 4);
        closeButton = new Button { Text = "Close" };
        Place(screen, closeButton, LayoutWidth - (3 * Margin) - (3 * ApplyWidth), Margin, ApplyWidth, LineHeight + 4);
        saveAsButton = new Button { Text = "Save as..." };
        Place(screen, saveAsButton, LayoutWidth - (2 * Margin) - (2 * ApplyWidth), Margin, ApplyWidth, LineHeight + 4);
        // Save is the main action, so it alone is filled with the accent; the other file commands keep the theme's outlined
        // button.
        saveButton = (Button)new PrimaryButtonVisual().FormsControlAsObject!;
        saveButton.Text = "Save";
        Place(screen, saveButton, LayoutWidth - Margin - ApplyWidth, Margin, ApplyWidth, LineHeight + 4);
        // The list holds only the rows on the page, so a frame costs the same for 50 tokens or 5,000; the scroll bar beside
        // it moves the page over the whole tree.
        AddTitle(screen, "TOKENS", Margin, TitleTop);
        AddTitle(screen, "DETAILS", DetailsLeft, TitleTop);
        tree = AddList(screen, Margin, PaneTop, TreeWidth - ScrollBarWidth, PaneHeight);
        tree.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        treePage = (int)((PaneHeight - 4) / TreeRowHeight);
        treeScroll = new ScrollBar { Minimum = 0, SmallChange = 1, LargeChange = treePage, ViewportSize = treePage };
        Place(screen, treeScroll, Margin + TreeWidth - ScrollBarWidth, PaneTop, ScrollBarWidth, PaneHeight);
        treeScroll.ValueChanged += OnTreeScrolled;

        // The details pane stacks the details, the value editor and the edit message, so the editor follows the details
        // however long they are instead of sitting at the bottom of the pane; long details scroll.
        var detailsPane = new ScrollViewer();
        Place(screen, detailsPane, DetailsLeft, PaneTop, DetailsWidth, PaneHeight);
        var details = new StackPanel { Spacing = Margin, X = PanePadding, Y = PanePadding, Width = DetailsInnerWidth };
        detailsPane.AddChild(details);
        detailsRows = EditorVisuals.Stack(horizontal: false, spacing: 6);
        details.Visual.AddChild(detailsRows);
        valueLabel = NewLabel(details, DetailsInnerWidth);
        var valueRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Margin };
        valueRow.Visual.WidthUnits = DimensionUnitType.RelativeToChildren;
        details.AddChild(valueRow);
        valueBox = new TextBox();
        Size(valueBox, DetailsInnerWidth - ApplyWidth - Margin, ValueBoxHeight);
        valueRow.AddChild(valueBox);
        applyButton = new Button { Text = "Apply" };
        Size(applyButton, ApplyWidth, 32);
        valueRow.AddChild(applyButton);
        messageLabel = NewLabel(details, DetailsInnerWidth);

        // Structural edits sit under the value editor, so the edit message above serves them too: rename and delete act on
        // the selection, and the add form adds to the selected group (EditorViewModel.AddParent).
        var renameRow = AddRow(details);
        renameBox = AddTextBox(renameRow, DetailsInnerWidth - (2 * (ApplyWidth + Margin)), "New name");
        renameButton = AddButton(renameRow, "Rename");
        deleteButton = AddButton(renameRow, "Delete");
        addLabel = NewLabel(details, DetailsInnerWidth);
        var addRow = AddRow(details);
        addNameBox = AddTextBox(addRow, AddNameWidth, "Name");
        addTypeBox = AddTextBox(addRow, AddTypeWidth, "Type, such as number");
        addValueBox = AddTextBox(addRow, DetailsInnerWidth - AddNameWidth - AddTypeWidth - (2 * Margin), "Value: one JSON value or {alias}");
        var addButtons = AddRow(details);
        addDescriptionBox = AddTextBox(addButtons, DetailsInnerWidth - (2 * (ApplyWidth + Margin)), "Description (optional)");
        addTokenButton = AddButton(addButtons, "Add token");
        addGroupButton = AddButton(addButtons, "Add group");
        AddTitle(screen, "PROBLEMS", Margin, ErrorsTop);
        errorsLabel = EditorVisuals.Text(string.Empty, DarkProStyling.ActiveStyle.Colors.Muted, fontSize: 12);
        errorsLabel.X = Margin + 90;
        errorsLabel.Y = ErrorsTop + 2;
        screen.Visual.AddChild(errorsLabel);
        errorList = AddList(screen, Margin, ErrorsTop + TitleHeight, LayoutWidth - (2 * Margin), ErrorsHeight - TitleHeight);

        // The unsaved-changes prompt, shown over the details pane while the editor waits for an answer.
        const float PromptLeft = DetailsLeft + ((DetailsWidth - PromptWidth) / 2);
        const float PromptTop = PaneTop + (2 * LineHeight);
        // A card behind the question and its buttons, so they do not mix with the details beneath them.
        const float CardPadding = 20;
        var colors = DarkProStyling.ActiveStyle.Colors;
        promptCard = EditorVisuals.Shape(colors.Surface2, cornerRadius: 6);
        promptCard.StrokeWidth = 1;
        promptCard.StrokeColor = colors.BorderHover;
        promptCard.X = PromptLeft - CardPadding;
        promptCard.Y = PromptTop - CardPadding;
        promptCard.Width = PromptWidth + (2 * CardPadding);
        promptCard.Height = (3 * LineHeight) + 32 + (2 * CardPadding);
        screen.Visual.AddChild(promptCard);
        promptLabel = AddLabel(screen, PromptLeft, PromptTop, PromptWidth);
        discardButton = new Button { Text = "Discard changes" };
        Place(screen, discardButton, PromptLeft, PromptTop + (3 * LineHeight), (PromptWidth - Margin) / 2, 32);
        keepButton = new Button { Text = "Keep editing" };
        Place(screen, keepButton, PromptLeft + ((PromptWidth + Margin) / 2), PromptTop + (3 * LineHeight), (PromptWidth - Margin) / 2, 32);
        ShowPrompt(null);
        discardButton.Click += (_, _) => AnswerPrompt(true);
        keepButton.Click += (_, _) => AnswerPrompt(false);

        editor = new EditorViewModel(fileAccess, this);

        tree.SelectionChanged += OnTreeSelectionChanged;
        tree.ItemClicked += OnTreeItemClicked;
        errorList.ItemClicked += OnErrorClicked;
        applyButton.Click += OnApplyClicked;
        renameButton.Click += OnRenameClicked;
        deleteButton.Click += OnDeleteClicked;
        addTokenButton.Click += OnAddTokenClicked;
        addGroupButton.Click += OnAddGroupClicked;
        saveButton.Click += OnSaveClicked;
        saveAsButton.Click += OnSaveAsClicked;
        newButton.Click += (_, _) => New();
        openButton.Click += (_, _) => Open();
        closeButton.Click += OnCloseClicked;
        editor.PropertyChanged += OnEditorChanged;
    }

    /// <summary>
    /// Opens a file through the head's file access, asking first about unsaved changes. A file it cannot read is shown,
    /// not thrown, and a cancelled pick leaves the open file as it was.
    /// </summary>
    public async void Open()
    {
        // async void: a UI action with nobody to await it, so every failure must end here.
        try
        {
            if (await editor.OpenAsync())
            {
                openProblem = null;
                saveNote = null;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // What the file system throws for a missing, locked, empty or malformed path.
            openProblem = "Could not open the file: " + exception.Message;
        }

        fileStale = true;
    }

    /// <summary>Starts a new, empty token file, asking first about unsaved changes.</summary>
    public async void New()
    {
        // async void: a UI action with nobody to await it; a new file reads and writes nothing, so it cannot fail.
        if (await editor.NewAsync())
        {
            openProblem = null;
            saveNote = null;
            fileStale = true;
        }
    }

    /// <inheritdoc/>
    public Task<bool> ConfirmDiscardChangesAsync(string fileName, CancellationToken cancellationToken)
    {
        // One question at a time: a second request while one is shown keeps editing.
        if (pendingPrompt is not null)
        {
            return Task.FromResult(false);
        }

        pendingPrompt = new TaskCompletionSource<bool>();
        ShowPrompt(fileName + " has unsaved changes. Discard them?");
        return pendingPrompt.Task;
    }

    private void AnswerPrompt(bool discard)
    {
        var pending = pendingPrompt;
        pendingPrompt = null;
        ShowPrompt(null);
        pending?.SetResult(discard);
    }

    private void ShowPrompt(string? question)
    {
        promptLabel.Text = question ?? string.Empty;
        promptCard.Visible = question is not null;
        promptLabel.IsVisible = question is not null;
        discardButton.IsVisible = question is not null;
        keepButton.IsVisible = question is not null;
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        // async void: a UI action with nobody to await it; closing reads and writes nothing, so it cannot fail.
        if (await editor.CloseAsync())
        {
            openProblem = null;
            saveNote = null;
            fileStale = true;
        }
    }

    /// <summary>Gets whether a file is open.</summary>
    public bool HasOpenFile => editor.Document is not null;

    /// <summary>Runs a snapshot's steps through the same handlers as the clicks they stand for.</summary>
    public async Task RunAsync(EditorSnapshot snapshot)
    {
        if (snapshot.Select is { } path)
        {
            editor.Select(path);
        }

        if (snapshot.JumpToError is { } index && index >= 0 && index < editor.Errors.Count)
        {
            editor.JumpTo(editor.Errors[index]);
        }

        if (snapshot.EditValue is { } text)
        {
            valueBox.Text = text;
            OnApplyClicked(this, EventArgs.Empty);
        }

        if (snapshot.AddGroup is { } group)
        {
            addNameBox.Text = group;
            OnAddGroupClicked(this, EventArgs.Empty);
        }

        if (snapshot.AddToken is { } token)
        {
            addNameBox.Text = token;
            addTypeBox.Text = snapshot.TokenType ?? string.Empty;
            addValueBox.Text = snapshot.TokenValue ?? string.Empty;
            addDescriptionBox.Text = snapshot.TokenDescription ?? string.Empty;
            OnAddTokenClicked(this, EventArgs.Empty);
        }

        if (snapshot.Rename is { } newName)
        {
            renameBox.Text = newName;
            OnRenameClicked(this, EventArgs.Empty);
        }

        if (snapshot.Delete)
        {
            OnDeleteClicked(this, EventArgs.Empty);
        }

        if (snapshot.SaveAs)
        {
            await SaveAsync(saveAs: true);
        }

        if (snapshot.Save)
        {
            await SaveAsync(saveAs: false);
        }
    }

    // async void: a UI action with nobody to await it; SaveAsync ends every failure itself.
    private async void OnSaveClicked(object? sender, EventArgs e) => await SaveAsync(saveAs: false);

    private async void OnSaveAsClicked(object? sender, EventArgs e) => await SaveAsync(saveAs: true);

    private async Task SaveAsync(bool saveAs)
    {
        if (editor.Document is null || editor.IsSaving)
        {
            return;
        }

        try
        {
            saveNote = await (saveAs ? editor.SaveAsAsync() : editor.SaveAsync()) ? "saved" : "not saved";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            saveNote = "could not save: " + exception.Message;
        }

        fileStale = true;
    }

    /// <summary>Redraws what changed since the last frame.</summary>
    public void Refresh()
    {
        if (fileStale)
        {
            fileStale = false;
            saveButton.IsEnabled = editor.Document is not null && !editor.IsSaving;
            saveAsButton.IsEnabled = editor.Document is not null && !editor.IsSaving;
            closeButton.IsEnabled = editor.Document is not null;
            var state = editor.IsUntitled ? "  (new file, not saved yet)" : editor.IsDirty ? "  (unsaved changes)" : string.Empty;
            fileLabel.Text = editor.FileName is { } name
                ? name + state + (saveNote is null ? string.Empty : "  [" + saveNote + "]")
                : openProblem ?? NoFile;
        }

        if (treeStale)
        {
            treeStale = false;
            selectionStale = true;
            treeRows = new List<TreeRow>(editor.VisibleNodes.Count);
            foreach (var node in editor.VisibleNodes)
            {
                treeRows.Add(new TreeRow(node));
            }

        }

        if (selectionStale)
        {
            selectionStale = false;
            ShowSelection();
        }

        var cursor = GumService.Default.Cursor;
        if (cursor.ScrollWheelChange != 0 && tree.Visual.HasCursorOver(cursor))
        {
            firstRow -= cursor.ScrollWheelChange * 3;
            pageStale = true;
        }

        if (pageStale)
        {
            pageStale = false;
            ShowPage();
        }

        if (detailsStale)
        {
            detailsStale = false;
            ShowDetails(editor.Details);
        }

        if (editStale)
        {
            editStale = false;
            var kind = editor.ValueEditKind;
            valueLabel.Text = kind switch
            {
                ValueEditKind.Number => "Value (a number)",
                ValueEditKind.RawJson => "Value (one JSON value)",
                _ => editor.Details?.InheritedNote ?? "Select a token to edit its value",
            };
            valueBox.Placeholder = kind switch
            {
                ValueEditKind.Number => "Enter a number",
                ValueEditKind.RawJson => "Enter one JSON value",
                _ => string.Empty,
            };
            valueBox.IsEnabled = kind != ValueEditKind.None;
            applyButton.IsEnabled = kind != ValueEditKind.None;
            messageLabel.Text = editor.EditMessage ?? string.Empty;
            var selected = editor.SelectedNode is not null;
            renameBox.IsEnabled = selected;
            renameButton.IsEnabled = selected;
            deleteButton.IsEnabled = selected;
            var open = editor.AddParent is not null;
            addLabel.Text = editor.AddParent switch
            {
                null => "Start or open a file to add tokens and groups",
                "" => "Add to the top level of the file",
                var parent => "Add to " + parent,
            };
            addNameBox.IsEnabled = open;
            addTypeBox.IsEnabled = open;
            addValueBox.IsEnabled = open;
            addDescriptionBox.IsEnabled = open;
            addTokenButton.IsEnabled = open;
            addGroupButton.IsEnabled = open;
        }

        if (errorsStale)
        {
            errorsStale = false;
            ShowErrors();
        }
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EditorViewModel.IsDirty) or nameof(EditorViewModel.IsSaving):
                fileStale = true;
                break;
            case nameof(EditorViewModel.FileName) or nameof(EditorViewModel.IsUntitled):
                fileStale = true;
                break;
            case nameof(EditorViewModel.Document):
                // AddParent follows the document as well as the selection.
                editStale = true;
                break;
            case nameof(EditorViewModel.VisibleNodes):
                treeStale = true;
                break;
            case nameof(EditorViewModel.SelectedNode):
                selectionStale = true;
                editStale = true;
                break;
            case nameof(EditorViewModel.Details):
                detailsStale = true;
                break;
            case nameof(EditorViewModel.ValueEditKind) or nameof(EditorViewModel.EditMessage):
                editStale = true;
                break;
            case nameof(EditorViewModel.Errors):
                errorsStale = true;
                break;
        }
    }

    private void ShowSelection()
    {
        var selected = editor.SelectedNode;
        var index = treeRows.FindIndex(r => ReferenceEquals(r.Node, selected));
        selectedRow = index >= 0 ? treeRows[index] : null;
        firstRow = RowWindow.ScrollIntoView(firstRow, index, treeRows.Count, treePage);
        ShowPage();

        // A new selection (or a new state of the selected token after an edit) starts the editor from its value: an alias as
        // written, so applying it unchanged keeps the alias; the details show the value it resolves to.
        valueBox.Text = editor.Details?.Alias ?? editor.Details?.Value ?? string.Empty;
        renameBox.Text = editor.SelectedNode?.Name ?? string.Empty;
    }

    private void ShowPage()
    {
        firstRow = RowWindow.Clamp(firstRow, treeRows.Count, treePage);
        showingSelection = true;

        // The items are made again only when the page shows other rows. A new selection only moves the highlight: making
        // the items again between a click's press and its release would leave the release on an item never pressed, so
        // the click (which expands a group) would be lost.
        if (!ReferenceEquals(shownRows, treeRows) || shownFirst != firstRow)
        {
            shownRows = treeRows;
            shownFirst = firstRow;
            var count = Math.Min(treePage, treeRows.Count - firstRow);
            var items = new List<ListBoxItem>(count);
            pageRows.Clear();
            pageList.Clear();
            for (var i = firstRow; i < firstRow + count; i++)
            {
                var row = treeRows[i];
                var item = (ListBoxItem)new TokenRowVisual(row.Node).FormsControlAsObject!;
                pageRows.Add(item, row);
                pageList.Add(row);
                items.Add(item);
            }

            tree.Items = items;
        }

        // By index: the list finds an object by the data behind its items, and these items have none.
        tree.SelectedIndex = selectedRow is null ? -1 : pageList.IndexOf(selectedRow);

        // Shown before Maximum and Value are set: the thumb's position is computed from the laid-out track.
        treeScroll.IsVisible = treeRows.Count > treePage;
        treeScroll.Maximum = Math.Max(0, treeRows.Count - treePage);
        treeScroll.Value = firstRow;
        showingSelection = false;
    }

    private void OnTreeScrolled(object? sender, EventArgs e)
    {
        if (!showingSelection)
        {
            firstRow = (int)Math.Round(treeScroll.Value);
            pageStale = true;
        }
    }

    private void ShowErrors()
    {
        var errors = editor.Errors;
        var rows = new List<ListBoxItem>(errors.Count);
        var errorCount = 0;
        problemRows.Clear();
        foreach (var error in errors)
        {
            var item = (ListBoxItem)new ProblemRowVisual(error).FormsControlAsObject!;
            problemRows.Add(item, error);
            rows.Add(item);
            errorCount += error.Severity == TokenErrorSeverity.Error ? 1 : 0;
        }

        errorsLabel.Text = ProblemSummary.Format(errorCount, errors.Count - errorCount);
        errorList.Items = rows;
    }

    private void OnTreeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // By index, as the page is shown: the list's SelectedObject is not the item for items added as ListBoxItems.
        if (!showingSelection && tree.SelectedIndex is var index && index >= 0 && index < pageList.Count)
        {
            editor.Select(pageList[index].Node.Path);
        }
    }

    private void OnTreeItemClicked(object? sender, EventArgs e)
    {
        if (sender is ListBoxItem item && pageRows.TryGetValue(item, out var row) && row.Node.IsGroup)
        {
            row.Node.IsExpanded = !row.Node.IsExpanded;
        }
    }

    private void OnErrorClicked(object? sender, EventArgs e)
    {
        if (sender is ListBoxItem item && problemRows.TryGetValue(item, out var error))
        {
            editor.JumpTo(error);
        }
    }

    private void OnApplyClicked(object? sender, EventArgs e)
    {
        if (editor.ValueEditKind != ValueEditKind.None)
        {
            // An applied edit replaces the last save's outcome, a failure included, with the unsaved-changes marker.
            if (editor.EditValue(valueBox.Text ?? string.Empty))
            {
                saveNote = null;
                fileStale = true;
            }
        }
    }

    private void OnRenameClicked(object? sender, EventArgs e)
    {
        if (editor.SelectedNode is not null)
        {
            Edited(editor.RenameSelected(renameBox.Text ?? string.Empty));
        }
    }

    private void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (editor.SelectedNode is not null)
        {
            Edited(editor.DeleteSelected());
        }
    }

    private void OnAddTokenClicked(object? sender, EventArgs e)
    {
        if (editor.Document is not null
            && Edited(editor.AddToken(addNameBox.Text ?? string.Empty, addTypeBox.Text, addValueBox.Text ?? string.Empty, addDescriptionBox.Text)))
        {
            // The type stays, for adding several tokens of one type.
            addNameBox.Text = string.Empty;
            addValueBox.Text = string.Empty;
            addDescriptionBox.Text = string.Empty;
        }
    }

    private void OnAddGroupClicked(object? sender, EventArgs e)
    {
        if (editor.Document is not null && Edited(editor.AddGroup(addNameBox.Text ?? string.Empty)))
        {
            addNameBox.Text = string.Empty;
        }
    }

    // An applied edit replaces the last save's outcome, a failure included, with the unsaved-changes marker.
    private bool Edited(bool applied)
    {
        if (applied)
        {
            saveNote = null;
            fileStale = true;
        }

        return applied;
    }

    private void ShowDetails(TokenDetails? details)
    {
        foreach (var row in detailsShown)
        {
            row.Parent = null;
        }

        detailsShown.Clear();
        if (details is null)
        {
            AddDetail(EditorVisuals.Text("Select a token or group to see its details.", DarkProStyling.ActiveStyle.Colors.Muted, width: detailsWidth));
            return;
        }

        AddDetail(EditorVisuals.DetailRow(details.IsGroup ? "Group" : "Token", details.Path, detailsWidth));
        AddDetail(EditorVisuals.DetailRow("Type", details.Type ?? "(none)", detailsWidth));
        if (!details.IsGroup)
        {
            var value = details.Value ?? "(no value)";
            AddDetail(EditorVisuals.DetailRow("Value", details.Alias is { } alias ? value + "   (alias " + alias + ")" : value, detailsWidth, swatch: details.Color));
        }

        if (details.Description is { } description)
        {
            AddDetail(EditorVisuals.DetailRow("Description", description, detailsWidth));
        }

        if (details.IsDeprecated)
        {
            AddDetail(EditorVisuals.DetailRow("Deprecated", details.DeprecationReason ?? "yes", detailsWidth, EditorVisuals.Warning));
        }

        if (details.IsInherited)
        {
            AddDetail(EditorVisuals.DetailRow("Inherited", details.InheritedNote ?? "through $extends", detailsWidth));
        }

        if (details.Extensions is { } extensions)
        {
            AddDetail(EditorVisuals.DetailRow("$extensions", extensions, detailsWidth));
        }

        foreach (var error in details.Errors)
        {
            AddDetail(EditorVisuals.Callout(error, detailsWidth));
        }
    }

    private void AddDetail(GraphicalUiElement row)
    {
        detailsRows.AddChild(row);
        detailsShown.Add(row);
    }

    private static void AddTitle(FrameworkElement screen, string text, float x, float y)
    {
        var title = EditorVisuals.Text(text, DarkProStyling.ActiveStyle.Colors.Muted, fontSize: 12, bold: true);
        title.X = x + 2;
        title.Y = y + 2;
        screen.Visual.AddChild(title);
    }

    private static Label AddLabel(FrameworkElement screen, float x, float y, float width)
    {
        // An absolute width makes the text wrap instead of widening the label.
        var label = new Label();
        label.Visual.WidthUnits = DimensionUnitType.Absolute;
        label.X = x;
        label.Y = y;
        label.Width = width;
        screen.AddChild(label);
        return label;
    }

    private static Label NewLabel(FrameworkElement parent, float width)
    {
        var label = new Label();
        label.Visual.WidthUnits = DimensionUnitType.Absolute;
        label.Width = width;
        parent.AddChild(label);
        return label;
    }

    private static StackPanel AddRow(FrameworkElement parent)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Margin };
        row.Visual.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.AddChild(row);
        return row;
    }

    private static TextBox AddTextBox(FrameworkElement row, float width, string placeholder)
    {
        var box = new TextBox { Placeholder = placeholder };
        Size(box, width, ValueBoxHeight);
        row.AddChild(box);
        return box;
    }

    private static Button AddButton(FrameworkElement row, string text)
    {
        var button = new Button { Text = text };
        Size(button, ApplyWidth, ValueBoxHeight);
        row.AddChild(button);
        return button;
    }

    private static ListBox AddList(FrameworkElement screen, float x, float y, float width, float height)
    {
        var list = new ListBox();
        Place(screen, list, x, y, width, height);
        return list;
    }

    private static void Place(FrameworkElement screen, FrameworkElement control, float x, float y, float width, float height)
    {
        Size(control, width, height);
        control.X = x;
        control.Y = y;
        screen.AddChild(control);
    }

    private static void Size(FrameworkElement control, float width, float height)
    {
        control.Visual.WidthUnits = DimensionUnitType.Absolute;
        control.Visual.HeightUnits = DimensionUnitType.Absolute;
        control.Width = width;
        control.Height = height;
    }

    // One row of the tree, kept by reference so the selection and paging find it.
    private sealed class TreeRow(TokenNodeViewModel node)
    {
        public TokenNodeViewModel Node { get; } = node;
    }
}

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

    // One spacing scale (phase 21, T21.4.1): 4 between a field's label and its control, 8 between controls in a row and
    // between rows, 16 at the window's edge, between panes, inside a pane and between sections.
    private const float Tight = 4;
    private const float Gap = 8;
    private const float Space = 16;

    // Every button and text box has one height, so a row's controls line up.
    private const float ControlHeight = 32;
    private const float ButtonWidth = 96;

    // The tree draws as many rows as fit (RowWindow).
    private const float TreeRowHeight = EditorVisuals.RowHeight;
    private const float TreeWidth = 424;
    private const float ScrollBarWidth = 24;

    // A pane title's line and the gap under it.
    private const float TitleHeight = 24;

    // The problems pane: its title and five rows.
    private const float ErrorsHeight = TitleHeight + (5 * EditorVisuals.RowHeight) + Space;
    private const float PromptWidth = 520;
    // Two lines of body text: a long file name wraps the question.
    private const float PromptTextHeight = 40;

    // Moves the file line's single line of body text to the middle of the top bar's buttons.
    private const float FileLabelOffset = 6;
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
    private readonly TextRuntime valueLabel;
    private readonly TextBox valueBox;
    private readonly Button applyButton;
    private readonly Button saveButton;
    private readonly Button saveAsButton;
    private readonly Button newButton;
    private readonly Button openButton;
    private readonly Button closeButton;
    private readonly RectangleRuntime promptScrim;
    private readonly RectangleRuntime promptCard;
    private readonly Label promptLabel;
    private readonly Button discardButton;
    private readonly Button keepButton;
    private TaskCompletionSource<bool>? pendingPrompt;
    private readonly TextBox renameBox;
    private readonly Button renameButton;
    private readonly Button deleteButton;
    private readonly TextRuntime addTarget;
    private readonly TextBox addNameBox;
    private readonly TextBox addTypeBox;
    private readonly TextBox addValueBox;
    private readonly TextBox addDescriptionBox;
    private readonly Button addTokenButton;
    private readonly Button addGroupButton;
    private readonly TextRuntime errorsLabel;
    private readonly ListBox errorList;
    private readonly float problemRowWidth;
    private readonly StackPanel editSection;
    private readonly StackPanel addSection;
    private readonly ContainerRuntime messageHolder;
    private GraphicalUiElement? shownMessage;
    private bool messageAtAdd;
    private bool treeNarrow;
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
        const float TitleTop = Space + ControlHeight + Space;
        const float PaneTop = TitleTop + TitleHeight;
        const float ErrorsTop = LayoutHeight - Space - ErrorsHeight;
        const float PaneHeight = ErrorsTop - Space - PaneTop;
        const float DetailsLeft = Space + TreeWidth + Space;
        const float DetailsWidth = LayoutWidth - DetailsLeft - Space;
        // The details pane's scroll bar takes a lane at its right edge when the details are long.
        const float DetailsInnerWidth = DetailsWidth - (2 * Space) - Gap;
        const float HalfWidth = (DetailsInnerWidth - Gap) / 2;
        detailsWidth = DetailsInnerWidth;

        // The top bar: the file line, and the file commands at the right with Save last.
        const float ButtonsLeft = LayoutWidth - Space - (5 * ButtonWidth) - (4 * Gap);
        fileLabel = AddLabel(screen, Space, Space + FileLabelOffset, ButtonsLeft - (2 * Space));
        newButton = AddTopButton(screen, new Button { Text = "New" }, ButtonsLeft);
        openButton = AddTopButton(screen, new Button { Text = "Open..." }, ButtonsLeft + ButtonWidth + Gap);
        closeButton = AddTopButton(screen, new Button { Text = "Close" }, ButtonsLeft + (2 * (ButtonWidth + Gap)));
        saveAsButton = AddTopButton(screen, new Button { Text = "Save as..." }, ButtonsLeft + (3 * (ButtonWidth + Gap)));
        // Save is the main action, so it alone is filled with the accent; the other file commands keep the theme's outlined
        // button.
        saveButton = (Button)new PrimaryButtonVisual().FormsControlAsObject!;
        saveButton.Text = "Save";
        AddTopButton(screen, saveButton, ButtonsLeft + (4 * (ButtonWidth + Gap)));

        // The list holds only the rows on the page, so a frame costs the same for 50 tokens or 5,000; the scroll bar beside
        // it moves the page over the whole tree, and the list takes its place while the whole tree fits.
        AddTitle(screen, "TOKENS", Space, TitleTop);
        AddTitle(screen, "DETAILS", DetailsLeft, TitleTop);
        tree = AddList(screen, Space, PaneTop, TreeWidth, PaneHeight);
        tree.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        treePage = (int)((PaneHeight - 4) / TreeRowHeight);
        treeScroll = new ScrollBar { Minimum = 0, SmallChange = 1, LargeChange = treePage, ViewportSize = treePage };
        Place(screen, treeScroll, Space + TreeWidth - ScrollBarWidth, PaneTop, ScrollBarWidth, PaneHeight);
        treeScroll.ValueChanged += OnTreeScrolled;

        // The details pane stacks the details, the edit section (the value editor, rename and delete, acting on the
        // selection) and the add section (adding to EditorViewModel.AddParent), divided by rules, so the editors follow the
        // details however long they are instead of sitting at the bottom of the pane; long details scroll. Form fields put
        // their label above the box; the read-only details keep a label column.
        var detailsPane = new ScrollViewer();
        Place(screen, detailsPane, DetailsLeft, PaneTop, DetailsWidth, PaneHeight);
        var details = new StackPanel { Spacing = Space, X = Space, Y = Space, Width = DetailsInnerWidth };
        detailsPane.AddChild(details);
        detailsRows = EditorVisuals.Stack(horizontal: false, spacing: Tight);
        details.Visual.AddChild(detailsRows);
        details.Visual.AddChild(EditorVisuals.Divider(DetailsInnerWidth));

        editSection = AddColumn(details, Gap, DetailsInnerWidth);
        editSection.Visual.AddChild(EditorVisuals.Title("EDIT"));
        var valueField = AddColumn(editSection, Tight, DetailsInnerWidth);
        valueLabel = EditorVisuals.Secondary(string.Empty, DetailsInnerWidth);
        valueField.Visual.AddChild(valueLabel);
        var valueRow = AddRow(valueField);
        valueBox = AddTextBox(valueRow, DetailsInnerWidth - ButtonWidth - Gap, string.Empty);
        applyButton = AddButton(valueRow, "Apply");
        var nameField = AddColumn(editSection, Tight, DetailsInnerWidth);
        nameField.Visual.AddChild(EditorVisuals.Secondary("Name"));
        var renameRow = AddRow(nameField);
        renameBox = AddTextBox(renameRow, DetailsInnerWidth - (2 * (ButtonWidth + Gap)), "New name");
        renameButton = AddButton(renameRow, "Rename");
        deleteButton = AddButton(renameRow, "Delete");
        details.Visual.AddChild(EditorVisuals.Divider(DetailsInnerWidth));

        addSection = AddColumn(details, Gap, DetailsInnerWidth);
        var addHeader = EditorVisuals.Stack(horizontal: true, spacing: Gap);
        addHeader.AddChild(EditorVisuals.Title("ADD"));
        addTarget = EditorVisuals.Secondary(string.Empty);
        addHeader.AddChild(addTarget);
        addSection.Visual.AddChild(addHeader);
        var addFirst = AddRow(addSection);
        addNameBox = AddField(addFirst, "Name", HalfWidth, "such as Speed");
        addTypeBox = AddField(addFirst, "Type", HalfWidth, "such as number");
        var addSecond = AddRow(addSection);
        addValueBox = AddField(addSecond, "Value", HalfWidth, "one JSON value or {alias}");
        addDescriptionBox = AddField(addSecond, "Description", HalfWidth, "optional");
        var addButtons = AddRow(addSection);
        var push = EditorVisuals.Stack(horizontal: true, spacing: 0);
        push.WidthUnits = DimensionUnitType.Absolute;
        push.Width = DetailsInnerWidth - (2 * ButtonWidth) - (2 * Gap);
        addButtons.Visual.AddChild(push);
        addTokenButton = AddButton(addButtons, "Add token");
        addGroupButton = AddButton(addButtons, "Add group");

        // A refused edit's message, shown at the end of the section whose button was used.
        messageHolder = EditorVisuals.Stack(horizontal: false, spacing: 0);
        messageHolder.Visible = false;
        messageHolder.Parent = editSection.Visual;

        var errorsHeader = EditorVisuals.Stack(horizontal: true, spacing: Space);
        errorsHeader.X = Space;
        errorsHeader.Y = ErrorsTop;
        errorsHeader.AddChild(EditorVisuals.Title("PROBLEMS"));
        errorsLabel = EditorVisuals.Secondary(string.Empty);
        errorsHeader.AddChild(errorsLabel);
        screen.Visual.AddChild(errorsHeader);
        errorList = AddList(screen, Space, ErrorsTop + TitleHeight, LayoutWidth - (2 * Space), ErrorsHeight - TitleHeight);
        problemRowWidth = LayoutWidth - (2 * Space) - ScrollBarWidth;

        // The unsaved-changes prompt, shown in the middle of the details pane while the editor waits for an answer, on a
        // card over a dimmed pane so it does not mix with the details beneath it. The dimming is a shape, which takes no
        // clicks.
        const float CardHeight = PromptTextHeight + ControlHeight + (3 * Space);
        const float PromptLeft = DetailsLeft + ((DetailsWidth - PromptWidth) / 2);
        const float PromptTop = PaneTop + ((PaneHeight - CardHeight) / 2) + Space;
        var colors = DarkProStyling.ActiveStyle.Colors;
        promptScrim = EditorVisuals.Shape(new Color(colors.Background.R, colors.Background.G, colors.Background.B, (byte)200), cornerRadius: 0);
        promptScrim.X = DetailsLeft;
        promptScrim.Y = PaneTop;
        promptScrim.Width = DetailsWidth;
        promptScrim.Height = PaneHeight;
        screen.Visual.AddChild(promptScrim);
        promptCard = EditorVisuals.Shape(colors.Surface2, cornerRadius: 6);
        promptCard.StrokeWidth = 1;
        promptCard.StrokeColor = colors.BorderHover;
        promptCard.X = PromptLeft - Space;
        promptCard.Y = PromptTop - Space;
        promptCard.Width = PromptWidth + (2 * Space);
        promptCard.Height = CardHeight;
        screen.Visual.AddChild(promptCard);
        promptLabel = AddLabel(screen, PromptLeft, PromptTop, PromptWidth);
        const float PromptButtonsTop = PromptTop + PromptTextHeight + Space;
        const float PromptButtonWidth = (PromptWidth - Gap) / 2;
        discardButton = new Button { Text = "Discard changes" };
        Place(screen, discardButton, PromptLeft, PromptButtonsTop, PromptButtonWidth, ControlHeight);
        keepButton = new Button { Text = "Keep editing" };
        Place(screen, keepButton, PromptLeft + PromptButtonWidth + Gap, PromptButtonsTop, PromptButtonWidth, ControlHeight);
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
        promptScrim.Visible = question is not null;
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

        // A user types only after the selection is drawn, which fills the boxes from it; without this the typed text
        // below would be replaced by that fill.
        Refresh();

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
            ShowMessage(editor.EditMessage);
            var selected = editor.SelectedNode is not null;
            renameBox.IsEnabled = selected;
            renameButton.IsEnabled = selected;
            deleteButton.IsEnabled = selected;
            var open = editor.AddParent is not null;
            addTarget.Text = editor.AddParent switch
            {
                null => "start or open a file to add tokens and groups",
                "" => "to the top level of the file",
                var parent => "to " + parent,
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
        var scrolls = treeRows.Count > treePage;
        treeScroll.IsVisible = scrolls;
        if (scrolls != treeNarrow)
        {
            treeNarrow = scrolls;
            tree.Width = scrolls ? TreeWidth - ScrollBarWidth : TreeWidth;
        }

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
            var item = (ListBoxItem)new ProblemRowVisual(error, problemRowWidth).FormsControlAsObject!;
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
            MessageAt(add: false);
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
            MessageAt(add: false);
            Edited(editor.RenameSelected(renameBox.Text ?? string.Empty));
        }
    }

    private void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (editor.SelectedNode is not null)
        {
            MessageAt(add: false);
            Edited(editor.DeleteSelected());
        }
    }

    private void OnAddTokenClicked(object? sender, EventArgs e)
    {
        MessageAt(add: true);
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
        MessageAt(add: true);
        if (editor.Document is not null && Edited(editor.AddGroup(addNameBox.Text ?? string.Empty)))
        {
            addNameBox.Text = string.Empty;
        }
    }

    // The same refusal from another section changes no message, so the move is redrawn here.
    private void MessageAt(bool add)
    {
        messageAtAdd = add;
        editStale = true;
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

    private void ShowMessage(string? message)
    {
        if (shownMessage is not null)
        {
            shownMessage.Parent = null;
            shownMessage = null;
        }

        messageHolder.Visible = message is not null;
        if (message is not null)
        {
            messageHolder.Parent = (messageAtAdd ? addSection : editSection).Visual;
            shownMessage = EditorVisuals.Callout(message, isError: true, detailsWidth);
            messageHolder.AddChild(shownMessage);
        }
    }

    private void AddDetail(GraphicalUiElement row)
    {
        detailsRows.AddChild(row);
        detailsShown.Add(row);
    }

    private static void AddTitle(FrameworkElement screen, string text, float x, float y)
    {
        var title = EditorVisuals.Title(text);
        title.X = x;
        title.Y = y;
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

    private static Button AddTopButton(FrameworkElement screen, Button button, float x)
    {
        Place(screen, button, x, Space, ButtonWidth, ControlHeight);
        return button;
    }

    private static StackPanel AddColumn(FrameworkElement parent, float spacing, float width)
    {
        var column = new StackPanel { Spacing = spacing };
        column.Visual.WidthUnits = DimensionUnitType.Absolute;
        column.Width = width;
        parent.AddChild(column);
        return column;
    }

    private static StackPanel AddRow(FrameworkElement parent)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap };
        row.Visual.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.AddChild(row);
        return row;
    }

    // A form field: its label above its box.
    private static TextBox AddField(FrameworkElement row, string label, float width, string placeholder)
    {
        var field = AddColumn(row, Tight, width);
        field.Visual.AddChild(EditorVisuals.Secondary(label));
        return AddTextBox(field, width, placeholder);
    }

    private static TextBox AddTextBox(FrameworkElement row, float width, string placeholder)
    {
        var box = new TextBox { Placeholder = placeholder };
        Size(box, width, ControlHeight);
        row.AddChild(box);
        return box;
    }

    private static Button AddButton(FrameworkElement row, string text)
    {
        var button = new Button { Text = text };
        Size(button, ButtonWidth, ControlHeight);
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

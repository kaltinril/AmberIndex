namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;
using Avalonia.Threading;

/// <summary>
/// What <see cref="MainView"/> shows and does: the editor core's <see cref="EditorViewModel"/>, plus the state that
/// belongs to the view rather than the file (the text typed into the boxes, the outcome of the last file command, the
/// unsaved-changes prompt) and the commands its buttons run.
/// </summary>
/// <remarks>
/// It owns no file I/O: the host passes the <see cref="IFileAccess"/> that opens and saves files (the desktop file
/// system, the browser's picker), and the view model is itself the <see cref="IUserPrompt"/>, shown as a card over the
/// view, so the same question serves the toolbar's Close, New and Open and the desktop window's close button. What an
/// edit did, or why it was refused, is told through <see cref="Toasts"/>.
/// </remarks>
public sealed partial class MainViewModel : INotifyPropertyChanged, IUserPrompt
{
    private const string ProductName = "AmberIndex Editor";

    private readonly DelegateCommand saveCommand;
    private readonly DelegateCommand saveAsCommand;
    private readonly DelegateCommand closeCommand;
    private readonly DelegateCommand applyCommand;
    private readonly DelegateCommand renameCommand;
    private readonly DelegateCommand deleteCommand;
    private readonly DelegateCommand addTokenCommand;
    private readonly DelegateCommand addGroupCommand;
    private readonly DelegateCommand undoCommand;
    private readonly DelegateCommand redoCommand;

    // The failures of looks for outside changes already said, so a failure repeated on every look is said once.
    private readonly HashSet<string> lookFaults = new(StringComparer.Ordinal);
    private TaskCompletionSource<bool>? pendingPrompt;
    private CancellationTokenRegistration promptCancellation;
    private string? fileNote;
    private bool fileNoteIsError;
    private bool messageAtAdd;
    private string valueText = string.Empty;
    private string renameText = string.Empty;
    private string addName = string.Empty;
    private string addType = string.Empty;
    private string addValue = string.Empty;
    private string addDescription = string.Empty;
    private IReadOnlyList<ProblemRow> problems = [];
    private IReadOnlyList<ProblemRow> detailProblems = [];
    private string problemSummary = ProblemSummary.Format(0, 0);
    private bool problemsExpanded = true;
    private ProblemRow? selectedProblem;
    private string? jumpedPath;
    private bool jumping;

    /// <summary>Creates the view model, with toasts timed on the UI thread.</summary>
    /// <param name="fileAccess">How the host opens and saves token files.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fileAccess"/> is <see langword="null"/>.</exception>
    public MainViewModel(IFileAccess fileAccess)
        : this(fileAccess, DispatcherShellScheduler.Instance)
    {
    }

    /// <summary>Creates the view model with the clock its toasts are timed by (a fake one in tests).</summary>
    internal MainViewModel(IFileAccess fileAccess, IShellScheduler scheduler)
    {
        ArgumentNullException.ThrowIfNull(fileAccess);
        ArgumentNullException.ThrowIfNull(scheduler);
        Toasts = new ToastQueue(scheduler);
        Editor = new EditorViewModel(fileAccess, this);
        Editor.PropertyChanged += OnEditorChanged;

        NewCommand = new DelegateCommand(() => Run(NewAsync));
        OpenCommand = new DelegateCommand(() => Run(OpenAsync));
        saveCommand = new DelegateCommand(() => Run(() => SaveAsync(saveAs: false)), CanSave);
        saveAsCommand = new DelegateCommand(() => Run(() => SaveAsync(saveAs: true)), CanSave);
        closeCommand = new DelegateCommand(() => Run(CloseFileAsync), () => HasFile);
        applyCommand = new DelegateCommand(Apply, () => CanEditValue);
        renameCommand = new DelegateCommand(RenameFromBox, () => HasSelection);
        deleteCommand = new DelegateCommand(DeleteFromButton, () => HasSelection);
        addTokenCommand = new DelegateCommand(AddToken, () => CanAdd);
        addGroupCommand = new DelegateCommand(AddGroup, () => CanAdd);
        undoCommand = new DelegateCommand(() => Undo(), () => Editor.CanUndo);
        redoCommand = new DelegateCommand(() => Redo(), () => Editor.CanRedo);
        DiscardCommand = new DelegateCommand(() => AnswerPrompt(true));
        KeepCommand = new DelegateCommand(() => AnswerPrompt(false));
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the editor core's view model: the open file, its tree, the selection, its details and problems.</summary>
    public EditorViewModel Editor { get; }

    /// <summary>Gets the toasts: what an edit or a save did, or why it was refused, some with an Undo.</summary>
    public ToastQueue Toasts { get; }

    /// <summary>Gets the command that undoes the last edit.</summary>
    public ICommand UndoCommand => undoCommand;

    /// <summary>Gets the command that redoes the last undone edit.</summary>
    public ICommand RedoCommand => redoCommand;

    /// <summary>
    /// Gets the window's (and the browser tab's) title: the open file's name (the active layer's), marked with <c>*</c>
    /// while any open file has unsaved changes, with the number of layers in a stack, then the product; only the product
    /// with no file open.
    /// </summary>
    public string WindowTitle => Editor.FileName is { } name
        ? name + (Editor.IsDirty ? "*" : string.Empty) + (Editor.IsStack ? " (" + LayerCountText + ")" : string.Empty) + " - " + ProductName
        : ProductName;

    /// <summary>Gets the command that starts a new file, asking first about unsaved changes.</summary>
    public ICommand NewCommand { get; }

    /// <summary>Gets the command that opens a file through the host, asking first about unsaved changes.</summary>
    public ICommand OpenCommand { get; }

    /// <summary>Gets the command that saves the open file where it came from (a new file asks where).</summary>
    public ICommand SaveCommand => saveCommand;

    /// <summary>Gets the command that saves the open file where the user chooses.</summary>
    public ICommand SaveAsCommand => saveAsCommand;

    /// <summary>Gets the command that closes the open file, asking first about unsaved changes.</summary>
    public ICommand CloseCommand => closeCommand;

    /// <summary>Gets the command that applies <see cref="ValueText"/> to the selected token.</summary>
    public ICommand ApplyCommand => applyCommand;

    /// <summary>Gets the command that renames the selection to <see cref="RenameText"/>.</summary>
    public ICommand RenameCommand => renameCommand;

    /// <summary>Gets the command that deletes the selection.</summary>
    public ICommand DeleteCommand => deleteCommand;

    /// <summary>Gets the command that adds a token from the add form.</summary>
    public ICommand AddTokenCommand => addTokenCommand;

    /// <summary>Gets the command that adds a group named <see cref="AddName"/>.</summary>
    public ICommand AddGroupCommand => addGroupCommand;

    /// <summary>Gets the prompt's answer that discards the unsaved changes.</summary>
    public ICommand DiscardCommand { get; }

    /// <summary>Gets the prompt's answer that keeps editing.</summary>
    public ICommand KeepCommand { get; }

    /// <summary>Gets whether a file is open.</summary>
    public bool HasFile => Editor.Document is not null;

    /// <summary>Gets whether no file is open, when the view shows its start card.</summary>
    public bool HasNoFile => Editor.Document is null;

    /// <summary>Gets the open file's name for the header, or the product name when none is open.</summary>
    public string Title => Editor.FileName ?? "No file open";

    /// <summary>Gets the status bar's text: the last file command's outcome, else the open file's state.</summary>
    public string StatusText => fileNote ?? (Editor.FileName is null
        ? "Open a token file or start a new one"
        : Editor.IsSaving ? "Saving..."
        : Editor.IsUntitled ? "New file, not saved yet"
        : Editor.IsDirty ? "Unsaved changes"
        : "No unsaved changes");

    /// <summary>Gets whether <see cref="StatusText"/> reports a failure (a file that could not be opened or saved).</summary>
    public bool StatusIsError => fileNote is not null && fileNoteIsError;

    /// <summary>Gets why the last open failed, for the start card, or <see langword="null"/>.</summary>
    public string? OpenProblem => HasNoFile && StatusIsError ? fileNote : null;

    /// <summary>Gets whether a node is selected.</summary>
    public bool HasSelection => Editor.SelectedNode is not null;

    /// <summary>Gets whether a file is open with nothing selected, when the details card says how to start.</summary>
    public bool ShowsSelectionHint => HasFile && !HasSelection;

    /// <summary>Gets whether the selected token's value can be edited.</summary>
    public bool CanEditValue => Editor.ValueEditKind != ValueEditKind.None;

    /// <summary>Gets whether the value is edited as raw JSON, which may span lines.</summary>
    public bool IsRawJsonValue => Editor.ValueEditKind == ValueEditKind.RawJson;

    /// <summary>Gets whether tokens and groups can be added (a file is open).</summary>
    public bool CanAdd => Editor.AddParent is not null;

    /// <summary>Gets the value editor's label.</summary>
    public string ValueLabel => Editor.ValueEditKind switch
    {
        ValueEditKind.Number => "Value (a number, or an {alias})",
        ValueEditKind.RawJson => "Value (one JSON value, or an {alias})",
        _ => Editor.Details?.InheritedNote ?? (Editor.SelectedNode is { IsGroup: true } ? "A group has no value; select a token to edit one." : "Select a token to edit its value."),
    };

    /// <summary>Gets the value box's placeholder.</summary>
    public string ValuePlaceholder => Editor.ValueEditKind switch
    {
        ValueEditKind.Number => "Enter a number",
        ValueEditKind.RawJson => "Enter one JSON value",
        _ => string.Empty,
    };

    /// <summary>Gets where the add form adds, in words.</summary>
    public string AddTarget => Editor.AddParent switch
    {
        null => "Start or open a file to add tokens and groups",
        "" => Editor.IsStack ? "To the top level of " + Editor.FileName : "To the top level of the file",
        var parent => "Into " + parent + (Editor.IsStack ? " in " + Editor.FileName : string.Empty),
    };

    /// <summary>Gets or sets the value box's text; a new selection fills it with the token's alias as written, else its value.</summary>
    public string ValueText
    {
        get => valueText;
        set => Set(ref valueText, value ?? string.Empty, nameof(ValueText));
    }

    /// <summary>Gets or sets the name box's text; a new selection fills it with the node's name.</summary>
    public string RenameText
    {
        get => renameText;
        set => Set(ref renameText, value ?? string.Empty, nameof(RenameText));
    }

    /// <summary>Gets or sets the add form's name.</summary>
    public string AddName
    {
        get => addName;
        set => Set(ref addName, value ?? string.Empty, nameof(AddName));
    }

    /// <summary>Gets or sets the add form's type; it stays after an add, for adding several tokens of one type.</summary>
    public string AddType
    {
        get => addType;
        set
        {
            if (addType == (value ?? string.Empty))
            {
                return;
            }

            addType = value ?? string.Empty;
            OnPropertyChanged(nameof(AddType));
            OnAddTypeChanged();
        }
    }

    /// <summary>Gets or sets the add form's value.</summary>
    public string AddValue
    {
        get => addValue;
        set => Set(ref addValue, value ?? string.Empty, nameof(AddValue));
    }

    /// <summary>Gets or sets the add form's description.</summary>
    public string AddDescription
    {
        get => addDescription;
        set => Set(ref addDescription, value ?? string.Empty, nameof(AddDescription));
    }

    /// <summary>Gets why the last value edit, rename or delete was refused, shown in the edit section; or <see langword="null"/>.</summary>
    public string? EditSectionMessage => messageAtAdd ? null : Editor.EditMessage;

    /// <summary>Gets why the last add was refused, shown in the add section; or <see langword="null"/>.</summary>
    public string? AddSectionMessage => messageAtAdd ? Editor.EditMessage : null;

    /// <summary>Gets every problem of the open file, in file order.</summary>
    public IReadOnlyList<ProblemRow> Problems => problems;

    /// <summary>Gets the problems that belong to the selected node.</summary>
    public IReadOnlyList<ProblemRow> DetailProblems => detailProblems;

    /// <summary>Gets the problems heading's counts.</summary>
    public string ProblemSummaryText => problemSummary;

    /// <summary>Gets whether the open file has any problem.</summary>
    public bool HasProblems => problems.Count > 0;

    /// <summary>Gets whether any problem of the open file is an error.</summary>
    public bool HasErrorProblems { get; private set; }

    /// <summary>Gets whether the open file has problems and all of them are warnings.</summary>
    public bool HasOnlyWarnings => HasProblems && !HasErrorProblems;

    /// <summary>Gets or sets whether the problems pane is open.</summary>
    public bool ProblemsExpanded
    {
        get => problemsExpanded;
        set => Set(ref problemsExpanded, value, nameof(ProblemsExpanded));
    }

    /// <summary>Gets whether the selected node has problems of its own.</summary>
    public bool HasDetailProblems => detailProblems.Count > 0;

    /// <summary>Gets or sets the problem the list shows selected; picking one selects its token or group.</summary>
    public ProblemRow? SelectedProblem
    {
        get => selectedProblem;
        set
        {
            if (ReferenceEquals(selectedProblem, value))
            {
                return;
            }

            selectedProblem = value;
            OnPropertyChanged(nameof(SelectedProblem));
            if (value is not null)
            {
                jumping = true;
                try
                {
                    Editor.JumpTo(value.Error);
                }
                finally
                {
                    jumping = false;
                }

                jumpedPath = Editor.SelectedNode?.Path;
            }
        }
    }

    /// <summary>
    /// Gets the tree's rows: the editor's visible nodes (every top-level node, and the children of each expanded group
    /// right after it), which the view shows in a virtualized list, so expanding a group of thousands costs one screen.
    /// </summary>
    public IReadOnlyList<TokenNodeViewModel> TreeRows => Editor.VisibleNodes;

    /// <summary>
    /// Gets or sets the node the tree shows selected. Setting a node selects it by path, so a node from a tree the
    /// editor has replaced since never throws; setting <see langword="null"/>, which a list does while its rows are
    /// replaced or on Ctrl+click, changes nothing (the view gives the list its selection back).
    /// </summary>
    public TokenNodeViewModel? SelectedTreeNode
    {
        get => Editor.SelectedNode;
        set
        {
            if (value is not null && !ReferenceEquals(value, Editor.SelectedNode))
            {
                Editor.Select(value.Path);
            }
        }
    }

    /// <summary>Gets whether the prompt (unsaved changes, or another question) is shown.</summary>
    public bool IsPromptOpen => pendingPrompt is not null;

    /// <summary>Gets the prompt's heading, such as "Discard unsaved changes?".</summary>
    public string PromptTitle { get; private set; } = "Discard unsaved changes?";

    /// <summary>Gets the prompt's question.</summary>
    public string PromptText { get; private set; } = string.Empty;

    /// <summary>Gets the text of the prompt's button that goes ahead (Discard changes, Replace value).</summary>
    public string PromptConfirmText { get; private set; } = "Discard changes";

    /// <summary>Gets the text of the prompt's button that keeps things as they are, which Escape presses.</summary>
    public string PromptCancelText { get; private set; } = "Keep editing";

    /// <summary>
    /// Gets whether the prompt's confirm answer loses something (discard changes, replace a value), so the keyboard starts
    /// on the cancel answer; otherwise (apply a rename) it starts on the confirm answer, which Enter presses.
    /// </summary>
    public bool PromptIsDestructive { get; private set; } = true;

    /// <summary>Gets the references the prompt's rename or move rewrites, listed in the card; empty for other questions.</summary>
    public IReadOnlyList<RewriteRow> PromptRewrites { get; private set; } = [];

    /// <summary>Gets whether the prompt lists references.</summary>
    public bool HasPromptRewrites => PromptRewrites.Count > 0;

    /// <inheritdoc/>
    public Task<bool> ConfirmDiscardChangesAsync(IReadOnlyList<string> fileNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileNames);
        var have = fileNames.Count == 1 ? " has" : " have";
        return AskAsync("Discard unsaved changes?", Names(fileNames) + have + " unsaved changes. Discard them, or keep editing?", "Discard changes", "Keep editing", cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> ConfirmReloadAsync(string fileName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return AskAsync(
            "Reload " + fileName + " from disk?",
            fileName + " changed on disk while you have unsaved changes to it. Reload it and lose your changes, or keep your version? Saving your version replaces the file on disk.",
            "Reload from disk",
            "Keep my version",
            cancellationToken);
    }

    /// <summary>
    /// Applies a change made outside the editor to a layer's file (the desktop head watches the files; see
    /// <see cref="EditorViewModel.ApplyExternalChangeAsync"/>), and says in a toast what it did.
    /// </summary>
    /// <param name="layer">The layer whose file changed.</param>
    /// <param name="content">The file's bytes now, or <see langword="null"/> when it no longer exists.</param>
    /// <returns>What it did; <see cref="ExternalChange.Busy"/> while another question is shown, so the head tells it again later.</returns>
    internal async Task<ExternalChange> ApplyExternalChangeAsync(EditorLayer layer, byte[]? content)
    {
        ArgumentNullException.ThrowIfNull(layer);

        // One question at a time: the reload question waits for the one shown, and nothing reloads under it.
        if (IsPromptOpen)
        {
            return ExternalChange.Busy;
        }

        var name = layer.FileName;
        var outcome = await Editor.ApplyExternalChangeAsync(layer, content).ConfigureAwait(true);
        switch (outcome)
        {
            case ExternalChange.Reloaded:
                Toasts.Show(ToastKind.Info, "Reloaded " + name + ": it changed on disk");
                break;
            case ExternalChange.KeptMine:
                Toasts.Show(ToastKind.Info, "Kept your version of " + name + "; saving it replaces the file on disk");
                break;
            case ExternalChange.Missing:
                Toasts.Show(ToastKind.Warning, name + " was deleted or moved outside the editor. It stays open; Save writes it back.");
                break;
        }

        return outcome;
    }

    /// <summary>
    /// Runs one look for changes made outside the editor (the desktop head's timer) so that it never faults unobserved: a
    /// failure is said in a warning toast, each different one once, and the next look runs as usual.
    /// </summary>
    /// <param name="look">The look, such as the head's watcher's poll.</param>
    /// <returns>A task that completes when the look has, whether it failed or not.</returns>
    internal async Task LookForExternalChangesAsync(Func<Task> look)
    {
        try
        {
            await look().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            var message = "Could not look for changes made outside the editor: " + exception.Message;
            if (lookFaults.Add(message))
            {
                Toasts.Show(ToastKind.Warning, message);
            }
        }
    }

    /// <summary>Shows the prompt with a question and two answers; Escape or the cancel answer gives false.</summary>
    /// <returns><see langword="true"/> for the confirm answer; <see langword="false"/> when another question is still shown.</returns>
    public Task<bool> AskAsync(string title, string text, string confirmText, string cancelText, CancellationToken cancellationToken = default) =>
        Ask(title, text, confirmText, cancelText, destructive: true, [], cancellationToken);

    private Task<bool> Ask(string title, string text, string confirmText, string cancelText, bool destructive, IReadOnlyList<RewriteRow> rewrites, CancellationToken cancellationToken)
    {
        // One question at a time: a second request while one is shown keeps things as they are.
        if (pendingPrompt is not null)
        {
            return Task.FromResult(false);
        }

        var prompt = new TaskCompletionSource<bool>();
        pendingPrompt = prompt;
        PromptTitle = title;
        PromptText = text;
        PromptConfirmText = confirmText;
        PromptCancelText = cancelText;
        PromptIsDestructive = destructive;
        PromptRewrites = rewrites;
        // A token may be cancelled on any thread; the answer changes what the view shows, so it is given on the UI thread.
        promptCancellation = cancellationToken.Register(() => Dispatcher.UIThread.Post(() => AnswerPrompt(false)));
        OnPropertyChanged(nameof(PromptTitle));
        OnPropertyChanged(nameof(PromptText));
        OnPropertyChanged(nameof(PromptConfirmText));
        OnPropertyChanged(nameof(PromptCancelText));
        OnPropertyChanged(nameof(PromptIsDestructive));
        OnPropertyChanged(nameof(PromptRewrites));
        OnPropertyChanged(nameof(HasPromptRewrites));
        OnPropertyChanged(nameof(IsPromptOpen));
        return prompt.Task;
    }

    /// <summary>
    /// Asks whether the host may close (the desktop window's close button): yes at once with no unsaved changes, else
    /// after the unsaved-changes prompt, as the toolbar's Close asks.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> when the user keeps editing, another question is still waiting for an answer, or a save
    /// is still running (which the status bar then says).
    /// </returns>
    public async Task<bool> RequestCloseAsync()
    {
        if (Editor.IsSaving)
        {
            SetFileNote("Wait for the save to finish, then close.", isError: false);
            return false;
        }

        return !Editor.IsDirty || await CloseFileAsync().ConfigureAwait(true);
    }

    /// <summary>Starts a new file, as the New button does.</summary>
    /// <returns>Whether the new file replaced the open one.</returns>
    public async Task<bool> NewAsync()
    {
        if (!await Editor.NewAsync().ConfigureAwait(true))
        {
            return false;
        }

        SetFileNote(null, isError: false);
        return true;
    }

    /// <summary>Opens a file through the host, as the Open button does; a file that cannot be read is reported, not thrown.</summary>
    /// <returns>Whether a file was opened.</returns>
    public async Task<bool> OpenAsync()
    {
        try
        {
            if (await Editor.OpenAsync().ConfigureAwait(true))
            {
                SetFileNote(null, isError: false);
                return true;
            }
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            // What the file system throws for a missing, locked or malformed path, and what a system picker throws when it
            // cannot be shown (a missing desktop portal); the open file stays as it was.
            SetFileNote("Could not open the file: " + exception.Message, isError: true);
        }

        return false;
    }

    /// <summary>
    /// Saves, as the Save or Save as button does; a file that cannot be written is reported, not thrown. In a stack Save
    /// writes every file with unsaved changes and the toast names them; Save as moves the active layer to a new file.
    /// </summary>
    /// <param name="saveAs">Whether to ask where to save.</param>
    /// <returns>Whether the file was written.</returns>
    public async Task<bool> SaveAsync(bool saveAs)
    {
        if (!CanSave())
        {
            return false;
        }

        var dirty = new List<EditorLayer>();
        foreach (var layer in Editor.Layers)
        {
            if (layer.IsDirty)
            {
                dirty.Add(layer);
            }
        }

        try
        {
            var saved = await (saveAs ? Editor.SaveAsAsync() : Editor.SaveAsync()).ConfigureAwait(true);
            var written = saveAs || !Editor.IsStack ? [Editor.FileName ?? string.Empty] : dirty.FindAll(layer => !layer.IsDirty).ConvertAll(layer => layer.FileName);
            SetFileNote(saved ? (written.Count > 0 ? "Saved" : "No unsaved changes") : "Not saved", isError: false);
            if (written.Count > 0 && (saved || Editor.IsStack))
            {
                Toasts.Show(ToastKind.Success, "Saved " + Names(written));
            }

            return saved;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            if (Editor.IsStack && dirty.FindAll(layer => !layer.IsDirty).ConvertAll(layer => layer.FileName) is { Count: > 0 } written)
            {
                Toasts.Show(ToastKind.Success, "Saved " + Names(written));
            }

            SetFileNote("Could not save: " + exception.Message, isError: true);
            Toasts.Show(ToastKind.Error, "Could not save: " + exception.Message);
            return false;
        }
    }

    /// <summary>Closes the open file, as the Close button does, asking first about unsaved changes.</summary>
    /// <returns>Whether the file was closed.</returns>
    public async Task<bool> CloseFileAsync()
    {
        if (!await Editor.CloseAsync().ConfigureAwait(true))
        {
            return false;
        }

        SetFileNote(null, isError: false);
        return true;
    }

    // async void: a button's command has nobody to await it. Open and save report their own failures; anything else is
    // reported here rather than ending the app with the user's unsaved edits. Only a failure the process cannot survive
    // goes on to the dispatcher.
    private async void Run(Func<Task<bool>> command)
    {
        try
        {
            await command().ConfigureAwait(true);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            SetFileNote("Something went wrong: " + exception.Message, isError: true);
        }
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is not (OutOfMemoryException or InsufficientExecutionStackException or AccessViolationException or System.Threading.ThreadAbortException);

    private bool CanSave() => HasFile && !Editor.IsSaving;

    private void AnswerPrompt(bool discard)
    {
        var prompt = pendingPrompt;
        if (prompt is null)
        {
            return;
        }

        pendingPrompt = null;
        promptCancellation.Dispose();
        OnPropertyChanged(nameof(IsPromptOpen));
        prompt.TrySetResult(discard);
    }

    private void SetFileNote(string? note, bool isError)
    {
        fileNote = note;
        fileNoteIsError = isError;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusIsError));
        OnPropertyChanged(nameof(OpenProblem));
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EditorViewModel.FileName) or nameof(EditorViewModel.IsUntitled):
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(WindowTitle));
                OnPropertyChanged(nameof(StatusText));
                break;
            case nameof(EditorViewModel.IsDirty):
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(WindowTitle));
                break;
            case nameof(EditorViewModel.Layers):
                RefreshLayers();
                break;
            case nameof(EditorViewModel.ActiveLayer):
                foreach (var row in layerRows)
                {
                    row.RaiseActiveChanged();
                }

                OnPropertyChanged(nameof(SelectedLayerRow));
                OnPropertyChanged(nameof(AddTarget));
                RaiseLayerCommands();
                break;
            case nameof(EditorViewModel.FilterLayer):
                OnPropertyChanged(nameof(SelectedLayerChoice));
                break;
            case nameof(EditorViewModel.CanUndo):
                undoCommand.RaiseCanExecuteChanged();
                break;
            case nameof(EditorViewModel.CanRedo):
                redoCommand.RaiseCanExecuteChanged();
                break;
            case nameof(EditorViewModel.Roots):
                RefreshFilterTypes();
                break;
            case nameof(EditorViewModel.IsFilterActive) or nameof(EditorViewModel.FilterMatchCount):
                OnPropertyChanged(nameof(MatchCountText));
                break;
            case nameof(EditorViewModel.FilterType):
                OnPropertyChanged(nameof(SelectedFilterType));
                break;
            case nameof(EditorViewModel.IsSaving):
                OnPropertyChanged(nameof(StatusText));
                saveCommand.RaiseCanExecuteChanged();
                saveAsCommand.RaiseCanExecuteChanged();
                break;
            case nameof(EditorViewModel.Document):
                OnPropertyChanged(nameof(HasFile));
                OnPropertyChanged(nameof(HasNoFile));
                OnPropertyChanged(nameof(OpenProblem));
                OnPropertyChanged(nameof(ShowsSelectionHint));
                OnPropertyChanged(nameof(CanAdd));
                OnPropertyChanged(nameof(AddTarget));
                CloseAdd();
                saveCommand.RaiseCanExecuteChanged();
                saveAsCommand.RaiseCanExecuteChanged();
                closeCommand.RaiseCanExecuteChanged();
                addTokenCommand.RaiseCanExecuteChanged();
                addGroupCommand.RaiseCanExecuteChanged();
                break;
            case nameof(EditorViewModel.SelectedNode):
                ForgetProblemIfMovedAway();
                OnPropertyChanged(nameof(SelectedTreeNode));
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(ShowsSelectionHint));
                OnPropertyChanged(nameof(ValueLabel));
                OnPropertyChanged(nameof(AddTarget));
                OnPropertyChanged(nameof(CanAdd));
                renameCommand.RaiseCanExecuteChanged();
                deleteCommand.RaiseCanExecuteChanged();
                addTokenCommand.RaiseCanExecuteChanged();
                addGroupCommand.RaiseCanExecuteChanged();
                break;
            case nameof(EditorViewModel.Details):
                // A new selection, or a new state of the selected token after an edit, starts the boxes from it: an alias as
                // written, so applying it unchanged keeps the alias, and any other value as the file writes it, so an alias
                // inside a composite stays one; the inspector shows the value it resolves to.
                ValueText = Editor.Details?.Alias ?? Editor.Details?.ValueJson ?? Editor.Details?.Value ?? string.Empty;
                LoadName();
                detailProblems = Rows(Editor.Details?.Errors ?? [], Editor);
                OnPropertyChanged(nameof(DetailProblems));
                OnPropertyChanged(nameof(HasDetailProblems));
                OnPropertyChanged(nameof(ValueLabel));
                LoadInspector();
                break;
            case nameof(EditorViewModel.ValueEditKind):
                OnPropertyChanged(nameof(CanEditValue));
                OnPropertyChanged(nameof(IsRawJsonValue));
                OnPropertyChanged(nameof(ValueLabel));
                OnPropertyChanged(nameof(ValuePlaceholder));
                applyCommand.RaiseCanExecuteChanged();
                break;
            case nameof(EditorViewModel.EditMessage):
                OnPropertyChanged(nameof(EditSectionMessage));
                OnPropertyChanged(nameof(AddSectionMessage));
                break;
            case nameof(EditorViewModel.Errors):
                ShowProblems();
                break;
            case nameof(EditorViewModel.VisibleNodes):
                // A list given new rows drops its selection, so the selection is offered again after the rows.
                OnPropertyChanged(nameof(TreeRows));
                if (!SelectCollapsedGroup())
                {
                    OnPropertyChanged(nameof(SelectedTreeNode));
                }

                break;
        }
    }

    // Picking a problem jumps to its token; once the selection moves elsewhere the problem is no longer picked, so picking
    // it again jumps again.
    private void ForgetProblemIfMovedAway()
    {
        if (selectedProblem is not null && !jumping && Editor.SelectedNode?.Path != jumpedPath)
        {
            selectedProblem = null;
            OnPropertyChanged(nameof(SelectedProblem));
        }
    }

    // A collapsed group hides the selection inside it; the details must never show a hidden row, so the outermost collapsed
    // group above the selection, which is visible, is selected instead, as Left on a token does. A selection from a
    // replaced tree (its top-level group is not among the current roots) is left for the rebuild to replace.
    private bool SelectCollapsedGroup()
    {
        if (Editor.SelectedNode is not { } node)
        {
            return false;
        }

        TokenNodeViewModel? root = node;
        TokenNodeViewModel? collapsed = null;
        for (var group = node.Parent; group is not null; group = group.Parent)
        {
            root = group;
            if (!group.IsExpanded)
            {
                collapsed = group;
            }
        }

        return collapsed is not null && Editor.Roots.Contains(root!) && Editor.Select(collapsed.Path);
    }

    private void ShowProblems()
    {
        problems = Rows(Editor.Errors, Editor);
        selectedProblem = null;
        var errors = 0;
        foreach (var problem in problems)
        {
            errors += problem.IsError ? 1 : 0;
        }

        problemSummary = ProblemSummary.Format(errors, problems.Count - errors);
        HasErrorProblems = errors > 0;
        OnPropertyChanged(nameof(Problems));
        OnPropertyChanged(nameof(SelectedProblem));
        OnPropertyChanged(nameof(ProblemSummaryText));
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(HasErrorProblems));
        OnPropertyChanged(nameof(HasOnlyWarnings));
    }

    // In a stack each problem names the file it is in.
    private static ProblemRow[] Rows(IReadOnlyList<TokenError> errors, EditorViewModel editor)
    {
        var rows = new ProblemRow[errors.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            string? file = null;
            if (editor.IsStack)
            {
                foreach (var layer in editor.Layers)
                {
                    if (ReferenceEquals(layer.Document, errors[i].Document))
                    {
                        file = layer.FileName;
                    }
                }
            }

            rows[i] = new ProblemRow(errors[i], file);
        }

        return rows;
    }

    private void Set<T>(ref T field, T value, string propertyName)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            OnPropertyChanged(propertyName);
        }
    }

    private void OnPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

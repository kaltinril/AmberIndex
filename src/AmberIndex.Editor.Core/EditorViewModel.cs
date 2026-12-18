using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>
/// The editor's top-level view model: the open token file, or the stack of them (<see cref="Layers"/>), its tree of tokens
/// and groups, the selected node's details, the problems and value edits.
/// </summary>
/// <remarks>
/// The tree, details and problems come from one live <see cref="TokenSet"/> holding every layer's document, so they
/// show types, aliases, <c>$extends</c> and overrides resolved. The set raises its events for every change to a document,
/// whether made through this view model or not, and the view model then replaces the tree from the set's listing,
/// keeping the selection and the expanded groups by path. The set raises its events on the thread that changes the
/// document, so change it on the thread that owns the view (the UI thread), as the view model's own edits do.
/// </remarks>
public sealed partial class EditorViewModel : INotifyPropertyChanged
{
    private const string NumberType = "number";
    private const string EditVerb = "edit ";
    private const string RootSuffix = ".$root";
    private const long MaxExactInteger = 1L << 53;
    private const string UntitledName = "untitled.tokens.json";

    /// <summary>
    /// The largest file the editor opens, in bytes (256 MB): the user picked the file, so the loader's 16 MB default, a
    /// guard against untrusted input, would only open a large file empty. A head that reads a file itself (a dropped file
    /// in the browser) checks it against this first.
    /// </summary>
    public const long MaxFileSize = 256L * 1024 * 1024;
    private static readonly JsonDocumentOptions LenientJson = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private const NumberStyles IntegerStyle = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowLeadingSign;

    private readonly IFileAccess fileAccess;
    private readonly IUserPrompt? prompt;
    private TokenSet tokens = new();
    private Dictionary<string, TokenNodeViewModel> nodes = new(StringComparer.Ordinal);
    private List<TokenNodeViewModel> orderedNodes = [];
    private List<TokenNodeViewModel> roots = [];
    private List<TokenNodeViewModel> visibleNodes = [];
    private Lazy<ReferenceIndex> references = new(() => ReferenceIndex.Build([]));
    private TokenNodeViewModel? selectedNode;
    private bool reportedDirty;
    private bool fileCommandRunning;
    private bool editing;
    private bool refreshPending;
    private bool deferVisibleNodes;
    private bool visibleNodesStale;
    private List<(TokenDocument Document, int Version)> referencesState = [];

    /// <summary>Creates the view model.</summary>
    /// <param name="fileAccess">How the head lets the user pick files.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fileAccess"/> is <see langword="null"/>.</exception>
    public EditorViewModel(IFileAccess fileAccess)
    {
        ArgumentNullException.ThrowIfNull(fileAccess);
        this.fileAccess = fileAccess;
    }

    /// <summary>Creates the view model with a way to ask the user before unsaved changes are discarded.</summary>
    /// <param name="fileAccess">How the head lets the user pick files.</param>
    /// <param name="prompt">How the head asks whether to discard unsaved changes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fileAccess"/> or <paramref name="prompt"/> is <see langword="null"/>.</exception>
    /// <remarks>Without a prompt (the other constructor), opening another file or closing discards unsaved changes.</remarks>
    public EditorViewModel(IFileAccess fileAccess, IUserPrompt prompt)
        : this(fileAccess)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        this.prompt = prompt;
    }

    /// <summary>Closes every open file, asking first when any has unsaved changes.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// <see langword="false"/> when the user keeps editing, or another file command (an open, save or save as) is still
    /// running; everything stays open.
    /// </returns>
    public async Task<bool> CloseAsync(CancellationToken cancellationToken = default)
    {
        if (fileCommandRunning)
        {
            return false;
        }

        if (Document is null)
        {
            return true;
        }

        if (!await MayDiscardChangesAsync(cancellationToken).ConfigureAwait(true) || fileCommandRunning)
        {
            return false;
        }

        Show(null);
        return true;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets the name of the open file (the <see cref="ActiveLayer"/>'s), <c>untitled.tokens.json</c> for a new one until
    /// its first save, or <see langword="null"/> when none is open.
    /// </summary>
    public string? FileName => activeLayer?.FileName;

    /// <summary>
    /// Gets whether the open file (the <see cref="ActiveLayer"/>) is a new one (<see cref="NewAsync"/>) that has never been
    /// saved, so it has no file to save into: <see cref="SaveAsync"/> asks where, as <see cref="SaveAsAsync"/> does.
    /// </summary>
    public bool IsUntitled => activeLayer is { IsUntitled: true };

    /// <summary>
    /// Gets the open document (the <see cref="ActiveLayer"/>'s), with every applied edit, or <see langword="null"/> when
    /// none is open.
    /// </summary>
    public TokenDocument? Document => activeLayer?.Document;

    /// <summary>
    /// Gets every problem of the open files (<see cref="TokenSet.Errors"/>): what loading them found and what resolving
    /// their types, aliases, pointers and <c>$extends</c> found, ordered by layer, line and column; empty when none is open.
    /// </summary>
    /// <remarks>
    /// Each entry's <see cref="TokenError.Document"/> is its layer's document, and its line and column count in that
    /// document's current text.
    /// </remarks>
    public IReadOnlyList<TokenError> Errors => tokens.Errors;

    /// <summary>Gets the top-level tokens and groups of the open file, in document order; empty when none is open.</summary>
    public IReadOnlyList<TokenNodeViewModel> Roots => roots;

    /// <summary>
    /// Gets the nodes a tree shows, in order: every top-level node, and the children of each expanded group right after it.
    /// </summary>
    public IReadOnlyList<TokenNodeViewModel> VisibleNodes => visibleNodes;

    /// <summary>
    /// Gets or sets the selected token or group, or <see langword="null"/>; selecting a node expands the groups above it.
    /// </summary>
    /// <exception cref="ArgumentException">The node is not in the current tree (it is from a file or state replaced since).</exception>
    public TokenNodeViewModel? SelectedNode
    {
        get => selectedNode;
        set
        {
            if (value is not null && !IsCurrent(value))
            {
                throw new ArgumentException("The node is not in the editor's current tree.", nameof(value));
            }

            Select(value);
        }
    }

    /// <summary>Gets what the details pane shows for the selected node, or <see langword="null"/> when none is selected.</summary>
    public TokenDetails? Details { get; private set; }

    /// <summary>
    /// Gets which value editor the selected node takes: none for a group, or for a token that exists only through
    /// <c>$extends</c>, whose value is written in the token it comes from.
    /// </summary>
    public ValueEditKind ValueEditKind => selectedNode switch
    {
        null or { IsGroup: true } or { IsInherited: true } => ValueEditKind.None,
        { Type: NumberType } => ValueEditKind.Number,
        _ => ValueEditKind.RawJson,
    };

    /// <summary>
    /// Gets the library's reason for refusing the last edit (a value, metadata or structure edit), or
    /// <see langword="null"/> when it applied, when the editor refused the text itself (see <see cref="EditMessage"/>), or
    /// after a new selection.
    /// </summary>
    public TokenError? EditError { get; private set; }

    /// <summary>
    /// Gets why the last edit (a value, metadata or structure edit) was refused, to show the user: the library's message,
    /// or the editor's own for text the number field or <see cref="EditTypedValue(object)"/> does not take; <see langword="null"/>
    /// when it applied, or after a new selection.
    /// </summary>
    public string? EditMessage { get; private set; }

    /// <summary>Selects the token or group at a path, expanding the groups above it.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <returns><see langword="false"/> when the open file has no token or group at the path; the selection is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool Select(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!nodes.TryGetValue(path, out var node))
        {
            return false;
        }

        Select(node);
        return true;
    }

    /// <summary>Selects the token or group a problem of <see cref="Errors"/> belongs to, expanding the groups above it.</summary>
    /// <param name="error">The problem.</param>
    /// <returns>
    /// <see langword="false"/> when the problem belongs to no node: one with the document as a whole (no path) or with the
    /// root group (the empty path); the selection is unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public bool JumpTo(TokenError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (NodeOf(error) is not { } node)
        {
            return false;
        }

        Select(node);
        return true;
    }

    /// <summary>
    /// Edits the selected token's value through the library: a <c>number</c> token's with
    /// <see cref="TokenDocument.SetValue(string, long)"/> for an integer <see cref="long"/> holds and
    /// <see cref="TokenDocument.SetValue(string, double)"/> otherwise, any other token's with
    /// <see cref="TokenDocument.SetRawValue(string, string)"/>. In a stack the layer that defines the token is edited, as
    /// for every edit of something that exists.
    /// </summary>
    /// <param name="text">
    /// A number for a <see cref="ValueEditKind.Number"/> token; one JSON value for any other; or, for either, an alias such
    /// as <c>{Enemy.Speed}</c>, which is written as the JSON string <c>"{Enemy.Speed}"</c>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the edit applied and the tree, details and problems show the edited document, or when
    /// <paramref name="text"/> has the value <see cref="Details"/> shows, which changes nothing;
    /// <see langword="false"/> when it was refused, with <see cref="EditMessage"/> (and, for a refusal by the library,
    /// <see cref="EditError"/>) saying why and the document, tree and selection unchanged.
    /// </returns>
    /// <remarks>
    /// The shown value is the resolved one, so an alias shows its target's value; applying that value, however it is
    /// spelled (<c>120.0</c>, <c>+120</c>, a raw value with other spacing or line breaks), must not replace the alias with a
    /// literal, so a number is compared with the resolved <see cref="double"/> and raw JSON with
    /// <see cref="JsonElement.DeepEquals(JsonElement, JsonElement)"/>. A number too small for a <see cref="double"/> (<c>1e-400</c>) is written as 0, as the
    /// library reads it.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The selection has no value to edit: nothing, a group, or a token inherited through <c>$extends</c>.
    /// </exception>
    public bool EditValue(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var kind = ValueEditKind;
        if (kind == ValueEditKind.None)
        {
            throw new InvalidOperationException("The selection has no value to edit: select a token written in the file.");
        }

        // The shown value is the resolved one, compared by value, so the same value typed another way (120.0, a raw
        // value with other line breaks) leaves an alias, and the file's own spelling, alone.
        var path = selectedNode!.Path;
        var document = LayerOf(selectedNode).Document;
        var shown = Details;
        TokenEditResult result;
        if (TokenDetails.AliasText(text) is { } alias)
        {
            // An alias as the box shows it ({Enemy.Speed}) is written by the library's SetAlias, as typed and escaped only
            // where JSON requires; the library refuses one that names no token.
            if (alias == shown?.Alias)
            {
                return Unchanged();
            }

            result = Edit(EditVerb + path, () => document.SetAlias(path, alias.Substring(1, alias.Length - 2)));
        }
        else if (kind == ValueEditKind.Number)
        {
            // An integer goes through the long overload first, so one beyond double precision is written exactly.
            if (long.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var integer))
            {
                if (integer is >= -MaxExactInteger and <= MaxExactInteger && shown?.Number == integer)
                {
                    return Unchanged();
                }

                result = Edit(EditVerb + path, () => document.SetValue(path, integer));
            }
            else if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                if (shown?.Number == number)
                {
                    return Unchanged();
                }

                result = Edit(EditVerb + path, () => document.SetValue(path, number));
            }
            else
            {
                SetEditOutcome(null, $"'{text}' is not a number. Enter a number such as 120 or 0.35.");
                return false;
            }
        }
        else
        {
            if (SameJson(text, shown?.Value))
            {
                return Unchanged();
            }

            result = Edit(EditVerb + path, () => document.SetRawValue(path, text));
        }

        return ValueEdited(result);
    }

    // The tree keeps the selection, which a typed value edited for another path (EditTypedValue(string, object)) leaves alone.
    private bool ValueEdited(TokenEditResult result)
    {
        if (result.Error is { } error)
        {
            SetEditOutcome(error, error.Message);
            return false;
        }

        // The set raised its events during the edit; the tree is replaced once, here, whichever events they were.
        if (refreshPending)
        {
            refreshPending = false;
            Rebuild(selectedNode?.Path, ExpandedPaths());
        }

        RaiseIfDirtyChanged();
        FinishStep();
        return true;
    }

    /// <summary>
    /// Gets the dot path of the group <see cref="AddToken"/> and <see cref="AddGroup"/> add to: the selected group, the
    /// group holding the selected token, or the root group (the empty string) when nothing or a top-level token is
    /// selected; <see langword="null"/> when no file is open. It changes only with <see cref="SelectedNode"/> or
    /// <see cref="Document"/>, which raise <see cref="PropertyChanged"/>, and raises none of its own.
    /// </summary>
    public string? AddParent => Document is null ? null : selectedNode switch
    {
        { IsGroup: true } group => group.Path,
        { Parent: { } parent } => parent.Path,
        _ => string.Empty,
    };

    /// <summary>
    /// Adds a token to the <see cref="AddParent"/> group through the library's
    /// <see cref="TokenDocument.AddToken(string, string, string, string)"/>, and selects it. In a stack it is written into
    /// the <see cref="ActiveLayer"/>, with the groups that layer lacks, and may override a token of a layer below; a path a
    /// layer above it writes is refused, since that layer's definition would hide the add.
    /// </summary>
    /// <param name="name">The token's name, joined to <see cref="AddParent"/> with a dot to make the path the library is given.</param>
    /// <param name="type">The token's <c>$type</c>; <see langword="null"/> or empty writes none.</param>
    /// <param name="value">
    /// One JSON value, or an alias such as <c>{Enemy.Speed}</c>, which is written as the JSON string <c>"{Enemy.Speed}"</c>;
    /// an alias holding a backslash is refused as malformed JSON.
    /// </param>
    /// <param name="description">The token's <c>$description</c>; <see langword="null"/> or empty writes none.</param>
    /// <returns>
    /// <see langword="true"/> when the token was added; <see langword="false"/> when it was refused, with
    /// <see cref="EditMessage"/> (and, for a refusal by the library, <see cref="EditError"/>) saying why and the document,
    /// tree and selection unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public bool AddToken(string name, string? type, string value, string? description)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        var document = OpenDocument();
        var path = PathInAddParent(name);

        // AliasText rules out quotes and braces inside the braces, so quoting it makes the JSON string of the alias as
        // typed; one holding a backslash is passed on unquoted, so the library refuses it as malformed JSON instead of
        // reading it as an escape.
        var json = TokenDetails.AliasText(value) is { } alias && alias.IndexOf('\\') < 0 ? "\"" + alias + "\"" : value;
        if (WrittenAbove(path))
        {
            return false;
        }

        return Structural("add " + path, () => document.AddToken(path, NullIfEmpty(type), json, NullIfEmpty(description)), path, fallbackPath: null, ExpandedPaths());
    }

    /// <summary>
    /// Adds an empty group to the <see cref="AddParent"/> group through the library's <see cref="TokenDocument.AddGroup"/>,
    /// and selects it; in a stack, in the <see cref="ActiveLayer"/>, refused as <see cref="AddToken"/> is for a path a layer
    /// above it writes.
    /// </summary>
    /// <param name="name">The group's name, joined to <see cref="AddParent"/> with a dot to make the path the library is given.</param>
    /// <returns>As for <see cref="AddToken"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public bool AddGroup(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var document = OpenDocument();
        var path = PathInAddParent(name);
        return !WrittenAbove(path) && Structural("add group " + path, () => document.AddGroup(path), path, fallbackPath: null, ExpandedPaths());
    }

    // A layer above the active one that writes the path overrides whatever an add writes there, so the add would change
    // the file and nothing shown: it is refused, naming the layer whose definition shows.
    private bool WrittenAbove(string path)
    {
        for (var i = layers.Count - 1; i >= 0 && layers[i] != activeLayer; i--)
        {
            if (layers[i].TryGetWritten(path, out _))
            {
                SetEditOutcome(null, path + " is already defined in " + layers[i].FileName + ", which overrides this layer; select that layer to edit it.");
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Deletes the selected token or group, with everything in it, through the library's <see cref="TokenDocument.Delete"/>,
    /// and selects the token or group after it in its group, else the one before it, else its group. In a stack it is
    /// deleted from the layer that defines it; when another layer writes it too, that layer's shows and stays selected.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when it was deleted; <see langword="false"/> when the library refused, for example because an
    /// alias names it, with <see cref="EditError"/> and <see cref="EditMessage"/> saying why and the document, tree and
    /// selection unchanged.
    /// </returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool DeleteSelected()
    {
        var (layer, node) = SelectedOrThrow();
        var siblings = node.Parent?.Children ?? roots;
        var index = 0;
        while (!ReferenceEquals(siblings[index], node))
        {
            index++;
        }

        var neighbour = index + 1 < siblings.Count ? siblings[index + 1] : index > 0 ? siblings[index - 1] : null;
        var parent = node.Parent?.Path;
        var next = layers.Exists(other => other != layer && other.TryGetWritten(node.Path, out _)) ? node.Path : neighbour?.Path ?? parent;
        return Structural("delete " + node.Path, () => layer.Document.Delete(node.Path), next, parent, ExpandedPaths());
    }

    /// <summary>
    /// Renames the selected token or group through the library's <see cref="TokenSet.Rename"/>, which rewrites every
    /// alias, <c>$ref</c> and <c>$extends</c> that names it or anything in it, in every layer, and selects it under its new
    /// name.
    /// </summary>
    /// <param name="newName">The new name; the token or group stays in its group.</param>
    /// <returns>
    /// <see langword="true"/> when it was renamed, or <paramref name="newName"/> is its current name, which changes nothing;
    /// <see langword="false"/> when the library refused, for example because the name is taken or not a valid name, with
    /// <see cref="EditError"/> and <see cref="EditMessage"/> saying why and the document, tree and selection unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="newName"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool RenameSelected(string newName)
    {
        ArgumentNullException.ThrowIfNull(newName);
        var (_, node) = SelectedOrThrow();
        var oldPath = node.Path;
        var dot = oldPath.LastIndexOf('.');
        var newPath = dot < 0 ? newName : oldPath[..(dot + 1)] + newName;

        return Structural("rename " + oldPath, () => tokens.Rename(oldPath, newName), newPath, fallbackPath: null, ExpandedPathsMoved(oldPath, newPath));
    }

    // The moved or renamed group, and the groups inside it, stay expanded under their new paths.
    private HashSet<string> ExpandedPathsMoved(string oldPath, string newPath)
    {
        var expanded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in ExpandedPaths())
        {
            expanded.Add(
                path == oldPath ? newPath
                : path.StartsWith(oldPath + ".", StringComparison.Ordinal) ? newPath + path[oldPath.Length..]
                : path);
        }

        return expanded;
    }

    // Applies a structural or metadata edit and replaces the tree once whether or not the set raised an event: adding or
    // deleting an empty group, or changing a description, changes no resolved value, so the set raises none.
    private bool Structural(string description, Func<TokenEditResult> edit, string? selectedPath, string? fallbackPath, HashSet<string> expandedPaths, string? stepBefore = null, string? stepAfter = null)
    {
        stepSelectionAfter = stepAfter;
        var result = Edit(description, edit, stepBefore);
        refreshPending = false;
        if (result.Error is { } error)
        {
            SetEditOutcome(error, error.Message);
            return false;
        }

        Rebuild(selectedPath, expandedPaths, fallbackPath);
        RaiseIfDirtyChanged();
        FinishStep();
        return true;
    }

    private TokenDocument OpenDocument() => Document ?? throw new InvalidOperationException("No file is open.");

    // The selection and the layer that defines it.
    private (EditorLayer Layer, TokenNodeViewModel Node) SelectedOrThrow() =>
        selectedNode is { } node
            ? (LayerOf(node), node)
            : throw new InvalidOperationException("Nothing is selected: select a token or group.");

    private string PathInAddParent(string name) => AddParent is { Length: > 0 } parent ? parent + "." + name : name;

    private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    /// <summary>
    /// Gets whether any open file has edits that are not saved (<see cref="EditorLayer.IsDirty"/>): its bytes differ from
    /// those it was opened with or last saved as, so undoing or editing back to the saved text makes it clean again. A head
    /// asks before discarding them.
    /// </summary>
    public bool IsDirty => layers.Exists(layer => layer.IsDirty);

    /// <summary>
    /// Gets whether a <see cref="SaveAsync"/> or <see cref="SaveAsAsync"/> is running; any file command asked for meanwhile
    /// (open, new, close, save, save as) does nothing and returns <see langword="false"/>, so a head may disable those
    /// commands while this is true.
    /// </summary>
    public bool IsSaving { get; private set; }

    /// <summary>
    /// Saves the open document through the head's <see cref="IFileAccess.SaveAsync"/>: the bytes
    /// <see cref="TokenDocument.Save(System.IO.Stream)"/> writes, so an untouched file is written back exactly as it was read.
    /// In a stack, saves every layer with unsaved changes into its own file, base first, and writes no other. A new file
    /// that was never saved (<see cref="EditorLayer.IsUntitled"/>) is saved as <see cref="SaveAsAsync"/> saves it.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// <see langword="false"/> when a file was not written: the head wrote nothing (the user cancelled), which ends the
    /// save, or another file command was still running (an open, or a save: <see cref="IsSaving"/>). The files written
    /// before that are clean and the others' <see cref="EditorLayer.IsDirty"/> is unchanged. <see langword="true"/> for a
    /// stack with no unsaved changes, which has nothing to write.
    /// </returns>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    /// <remarks>
    /// What the head throws for a file it cannot write (an <see cref="System.IO.IOException"/>) reaches the caller; in a
    /// stack as an <see cref="System.IO.IOException"/> whose message names the file, with the layers already written clean
    /// and the rest not written. Every layer's bytes are taken when the save starts, so the files belong to one state.
    /// </remarks>
    public Task<bool> SaveAsync(CancellationToken cancellationToken = default)
    {
        OpenDocument();
        return WriteAsync(layers.Count == 1 ? [layers[0]] : layers.FindAll(layer => layer.IsDirty), saveAs: false, cancellationToken);
    }

    /// <summary>
    /// Saves the open document (the <see cref="ActiveLayer"/>'s only) where the user chooses, through the head's
    /// <see cref="IFileAccess.SaveAsAsync"/>, with the bytes <see cref="SaveAsync"/> writes; the chosen file becomes the open
    /// file, which later saves write to.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// <see langword="false"/> when nothing was written: the user cancelled, the head cannot save, or another file command
    /// was still running; <see cref="FileName"/>, <see cref="IsUntitled"/> and <see cref="IsDirty"/> are unchanged.
    /// </returns>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    /// <remarks>What the head throws for a file it cannot write (an <see cref="System.IO.IOException"/>) reaches the caller.</remarks>
    public Task<bool> SaveAsAsync(CancellationToken cancellationToken = default)
    {
        OpenDocument();
        return WriteAsync([activeLayer!], saveAs: true, cancellationToken);
    }

    /// <summary>
    /// Starts a new, empty token file in place of every open one: the document <see cref="TokenDocument.Create()"/> makes, named
    /// <c>untitled.tokens.json</c> (<see cref="IsUntitled"/>) and clean until it is edited.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// <see langword="false"/> when the user keeps unsaved changes, or another file command is still running, leaving the
    /// current file open.
    /// </returns>
    /// <remarks>When an open file has unsaved changes, the head's <see cref="IUserPrompt"/> is asked first.</remarks>
    public async Task<bool> NewAsync(CancellationToken cancellationToken = default)
    {
        if (fileCommandRunning || !await MayDiscardChangesAsync(cancellationToken).ConfigureAwait(true) || fileCommandRunning)
        {
            return false;
        }

        Show(new EditorLayer(TokenDocument.Create(), UntitledName, file: null, isUntitled: true));
        return true;
    }

    /// <summary>Asks the user for a token file and opens it in place of every open one.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// <see langword="false"/> when the user keeps unsaved changes or cancels the pick, or another file command (an open,
    /// save or save as) is still running, leaving the current file open.
    /// </returns>
    /// <remarks>
    /// When an open file has unsaved changes, the head's <see cref="IUserPrompt"/> is asked first. A file whose content has
    /// problems (malformed JSON, invalid names, unknown members) still opens; its problems are listed in <see cref="Errors"/>.
    /// </remarks>
    public async Task<bool> OpenAsync(CancellationToken cancellationToken = default)
    {
        // Asked before the head's file picker opens. Resume on the caller's context: PropertyChanged must reach UI
        // bindings on the UI thread.
        if (fileCommandRunning || !await MayDiscardChangesAsync(cancellationToken).ConfigureAwait(true) || fileCommandRunning)
        {
            return false;
        }

        if (await ReadLayerAsync(cancellationToken).ConfigureAwait(true) is not { } layer)
        {
            return false;
        }

        Show(layer);
        return true;
    }

    private async Task<EditorLayer?> ReadLayerAsync(CancellationToken cancellationToken)
    {
        OpenedFile? file;
        fileCommandRunning = true;
        try
        {
            file = await fileAccess.OpenAsync(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            fileCommandRunning = false;
        }

        return file is null
            ? null
            : new EditorLayer(TokenDocument.Load(file.Content.Span, new TokenLoadOptions { MaxFileSize = MaxFileSize }), file.Name, file.File, isUntitled: false);
    }

    // One file command at a time: the head's dialogs leave its window live, so the files shown could otherwise change
    // under a save still running. Set before the first await, so a double click cannot run a command twice.
    private async Task<bool> WriteAsync(List<EditorLayer> targets, bool saveAs, CancellationToken cancellationToken)
    {
        if (fileCommandRunning)
        {
            return false;
        }

        fileCommandRunning = true;
        var (name, untitled) = (FileName, IsUntitled);
        var names = layers.ConvertAll(layer => (layer.FileName, layer.File));
        SetSaving(true);
        try
        {
            // Taken together, before the first write waits: an edit made meanwhile is in none of the files.
            var contents = targets.ConvertAll(layer => (Layer: layer, layer.Document.Version, Bytes: layer.CurrentBytes()));
            foreach (var (layer, version, content) in contents)
            {
                bool written;
                try
                {
                    written = await WriteLayerAsync(layer, content, saveAs || layer.IsUntitled, cancellationToken).ConfigureAwait(true);
                }
                catch (Exception exception) when (!saveAs && !layer.IsUntitled && exception is InPlaceFileWriter.PartlyWrittenException or { InnerException: InPlaceFileWriter.PartlyWrittenException })
                {
                    // Only a write that began in the layer's own file can have left part of it there; a save refused before
                    // writing, or a save as, which writes another file, leaves the layer's file as it was.
                    layer.MarkWriteFailed();
                    throw;
                }

                if (!written)
                {
                    return false;
                }

                layer.MarkSaved(version, content);
            }

            return true;
        }
        finally
        {
            fileCommandRunning = false;
            SetSaving(false);
            if (FileName != name)
            {
                OnPropertyChanged(nameof(FileName));
            }

            if (IsUntitled != untitled)
            {
                OnPropertyChanged(nameof(IsUntitled));
            }

            // A save as moves its layer to another file, which a list of the layers shows and a head watching the files
            // follows, even under the same name.
            if (!names.SequenceEqual(layers.ConvertAll(layer => (layer.FileName, layer.File))))
            {
                OnPropertyChanged(nameof(Layers));
            }

            RaiseIfDirtyChanged();
        }
    }

    private async Task<bool> WriteLayerAsync(EditorLayer layer, byte[] content, bool saveAs, CancellationToken cancellationToken)
    {
        try
        {
            if (!saveAs)
            {
                return await fileAccess.SaveAsync(layer.File, layer.FileName, content, cancellationToken).ConfigureAwait(true);
            }

            var openElsewhere = new List<object>();
            foreach (var other in layers)
            {
                if (other != layer && other.File is { } file)
                {
                    openElsewhere.Add(file);
                }
            }

            if (await fileAccess.SaveAsAsync(layer.FileName, content, openElsewhere, cancellationToken).ConfigureAwait(true) is not { } saved)
            {
                return false;
            }

            layer.MarkSavedAs(saved);
            return true;
        }
        catch (Exception exception) when (IsStack && exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException(layer.FileName + ": " + exception.Message, exception);
        }
    }

    // Replaces every open file with one (none when closed) and shows it from the top, collapsed and with nothing selected.
    private void Show(EditorLayer? layer)
    {
        var (wasStack, wasUntitled) = (IsStack, IsUntitled);
        Attach(layer?.Document);
        layers = layer is null ? [] : [layer];
        SetActive(layer);
        OnPropertyChanged(nameof(Layers));
        RaiseActiveChanged(wasUntitled);
        if (wasStack)
        {
            OnPropertyChanged(nameof(IsStack));
        }

        ClearHistory();
        ResetFilter();
        Rebuild(selectedPath: null, expandedPaths: null);
        RaiseIfDirtyChanged();
    }

    private Task<bool> MayDiscardChangesAsync(CancellationToken cancellationToken) => MayDiscardAsync(layers, cancellationToken);

    private async Task<bool> MayDiscardAsync(List<EditorLayer> closing, CancellationToken cancellationToken)
    {
        var dirty = closing.FindAll(layer => layer.IsDirty);
        return dirty.Count == 0 || prompt is null
            || await prompt.ConfirmDiscardChangesAsync(dirty.ConvertAll(layer => layer.FileName), cancellationToken).ConfigureAwait(true);
    }

    // The opened document joins a new live set (none when the file is closed); the previous files' set, and the
    // documents it holds, are dropped.
    private void Attach(TokenDocument? document)
    {
        tokens.Changed -= OnTokensChanged;
        tokens.ErrorsChanged -= OnTokensErrorsChanged;
        var next = new TokenSet();
        if (document is not null)
        {
            next.AddLayer(document);
        }

        next.Changed += OnTokensChanged;
        next.ErrorsChanged += OnTokensErrorsChanged;
        tokens = next;
    }

    private void OnTokensChanged(TokenSetChangedEventArgs e) => OnSetChanged();

    private void OnTokensErrorsChanged(TokenErrorsChangedEventArgs e) => OnSetChanged();

    // An edit made through the view model (EditValue, an add, a delete, a rename) or a change to the stack refreshes once when
    // it returns; any other change to a document refreshes here.
    private void OnSetChanged()
    {
        if (editing)
        {
            refreshPending = true;
            return;
        }

        // The history's steps are differences from the text the editor last wrote, which this change replaced.
        ClearHistory();
        Rebuild(selectedNode?.Path, ExpandedPaths());
        RaiseIfDirtyChanged();
    }

    // Applies an edit as one undo step, recorded with the selection it started from, or with stepSelection, the token an
    // edit addressed by path changes, so undoing it shows that token. A library edit is refused whole, leaving the text. Every
    // layer is compared with its text from before, so the step holds whichever of them the edit changed.
    private TokenEditResult Edit(string description, Func<TokenEditResult> edit, string? stepSelection = null)
    {
        OpenDocument();
        if (ChangedOutside())
        {
            ClearHistory();
        }

        var before = layers.ConvertAll(layer => layer.CurrentBytes());
        var selectedBefore = stepSelection ?? selectedNode?.Path;
        var expandedBefore = ExpandedPaths();
        TokenEditResult result;
        editing = true;
        try
        {
            result = edit();
        }
        finally
        {
            editing = false;
            MarkHistoryVersions();
        }

        if (result.Error is null)
        {
            Record(description, before, selectedBefore, expandedBefore);
        }

        return result;
    }

    // Replaces the tree from the set's current listing, so the old listing (and the state of the set it keeps alive) is
    // dropped.
    private void Rebuild(string? selectedPath, HashSet<string>? expandedPaths, string? fallbackPath = null, bool orAncestor = false)
    {
        var nextNodes = new Dictionary<string, TokenNodeViewModel>(StringComparer.Ordinal);
        var nextOrdered = new List<TokenNodeViewModel>();
        var nextRoots = new List<TokenNodeViewModel>();
        var listing = tokens.GetTokens();
        foreach (var info in listing)
        {
            // The listing names each group before what it holds, and a name never holds a dot.
            var path = info.Path;
            var dot = path.LastIndexOf('.');
            var parent = dot < 0 ? null : nextNodes.GetValueOrDefault(path[..dot]);
            var node = new TokenNodeViewModel(info, TokenDetails.ColorOf(tokens, info), parent, expandedPaths?.Contains(path) == true, OnExpandedChanged);
            nextNodes.Add(path, node);
            nextOrdered.Add(node);
            if (parent is null)
            {
                nextRoots.Add(node);
            }
            else if (!node.IsGroup)
            {
                for (var group = parent; group is not null; group = group.Parent)
                {
                    group.TokenCount++;
                }
            }
        }

        nodes = nextNodes;
        orderedNodes = nextOrdered;
        roots = nextRoots;

        // Built when first asked for, from this listing, so it describes the state the tree shows; once per version of the
        // documents and order of the layers, however often the tree is rebuilt.
        var state = layers.ConvertAll(layer => (layer.Document, layer.Document.Version));
        if (!CollectionsMarshal.AsSpan(state).SequenceEqual(CollectionsMarshal.AsSpan(referencesState)))
        {
            references = new Lazy<ReferenceIndex>(() => ReferenceIndex.Build(listing));
            referencesState = state;
        }

        var filtered = ApplyFilter();
        visibleNodes = ListVisibleNodes();
        OnPropertyChanged(nameof(Errors));
        OnPropertyChanged(nameof(Roots));
        OnPropertyChanged(nameof(VisibleNodes));
        if (filtered)
        {
            RaiseFilterResults();
        }

        var selected = (selectedPath is null ? null : NodeAt(selectedPath, orAncestor))
            ?? (fallbackPath is null ? null : nodes.GetValueOrDefault(fallbackPath));
        Select(selected, refresh: true);
    }

    // The node at a path, or with orAncestor, the nearest group above it that exists.
    private TokenNodeViewModel? NodeAt(string path, bool orAncestor)
    {
        while (true)
        {
            if (nodes.TryGetValue(path, out var node))
            {
                return node;
            }

            var dot = path.LastIndexOf('.');
            if (!orAncestor || dot < 0)
            {
                return null;
            }

            path = path[..dot];
        }
    }

    private void Select(TokenNodeViewModel? node, bool refresh = false)
    {
        ExpandAncestors(node);
        if (ReferenceEquals(node, selectedNode) && !refresh)
        {
            return;
        }

        var previousKind = ValueEditKind;
        var previousNode = selectedNode;
        var previousDetails = Details;
        selectedNode = node;
        Details = node is not null && tokens.TryGetInfo(node.Path, out var info) ? TokenDetails.Describe(tokens, info, ErrorsOf(node), references, OwnTypeAt, DefiningLayer(info), OverriddenBy(info)) : null;
        if (!ReferenceEquals(previousNode, node))
        {
            OnPropertyChanged(nameof(SelectedNode));
        }

        if (!ReferenceEquals(previousDetails, Details))
        {
            OnPropertyChanged(nameof(Details));
        }

        if (previousKind != ValueEditKind)
        {
            OnPropertyChanged(nameof(ValueEditKind));
        }

        SetEditOutcome(null, null);
    }

    private void ExpandAncestors(TokenNodeViewModel? node)
    {
        deferVisibleNodes = true;
        try
        {
            for (var group = node?.Parent; group is not null; group = group.Parent)
            {
                group.IsExpanded = true;
            }
        }
        finally
        {
            deferVisibleNodes = false;
        }

        if (visibleNodesStale)
        {
            RefreshVisibleNodes();
        }
    }

    private void OnExpandedChanged(TokenNodeViewModel node)
    {
        // A node of a replaced tree (one a view still holds) changes nothing the editor shows.
        if (!IsCurrent(node))
        {
            return;
        }

        if (deferVisibleNodes)
        {
            visibleNodesStale = true;
            return;
        }

        RefreshVisibleNodes();
    }

    private void RefreshVisibleNodes()
    {
        visibleNodesStale = false;
        visibleNodes = ListVisibleNodes();
        OnPropertyChanged(nameof(VisibleNodes));
    }

    private List<TokenNodeViewModel> ListVisibleNodes()
    {
        var visible = new List<TokenNodeViewModel>();
        var pending = new Stack<TokenNodeViewModel>();
        PushReversed(pending, roots);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (filterShown is not null && !filterShown.Contains(node))
            {
                continue;
            }

            visible.Add(node);
            if (node.IsExpanded)
            {
                PushReversed(pending, node.Children);
            }
        }

        return visible;
    }

    private static void PushReversed(Stack<TokenNodeViewModel> stack, IReadOnlyList<TokenNodeViewModel> items)
    {
        for (var i = items.Count - 1; i >= 0; i--)
        {
            stack.Push(items[i]);
        }
    }

    private HashSet<string> ExpandedPaths()
    {
        var expanded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in nodes.Values)
        {
            if (node.IsExpanded)
            {
                expanded.Add(node.Path);
            }
        }

        return expanded;
    }

    private bool IsCurrent(TokenNodeViewModel node) => nodes.TryGetValue(node.Path, out var current) && ReferenceEquals(current, node);

    // Every error path names a listed token or group, except a pathless one, the root group's (the empty path), and
    // InvalidRootToken's `<group>.$root` for a $root object that is not a token, which only its group reaches.
    private TokenNodeViewModel? NodeOf(TokenError error)
    {
        if (error.Path is not { } path)
        {
            return null;
        }

        if (nodes.TryGetValue(path, out var node))
        {
            return node;
        }

        return error.Kind == TokenErrorKind.InvalidRootToken && path.EndsWith(RootSuffix, StringComparison.Ordinal)
            ? nodes.GetValueOrDefault(path[..^RootSuffix.Length])
            : null;
    }

    private List<TokenError> ErrorsOf(TokenNodeViewModel node)
    {
        var errors = new List<TokenError>();
        foreach (var error in tokens.Errors)
        {
            if (ReferenceEquals(NodeOf(error), node))
            {
                errors.Add(error);
            }
        }

        return errors;
    }

    private void SetSaving(bool saving)
    {
        IsSaving = saving;
        OnPropertyChanged(nameof(IsSaving));
    }

    private void RaiseIfDirtyChanged()
    {
        foreach (var layer in layers)
        {
            layer.RaiseIfDirtyChanged();
        }

        if (reportedDirty != IsDirty)
        {
            reportedDirty = IsDirty;
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    private bool Unchanged()
    {
        SetEditOutcome(null, null);
        return true;
    }

    // The typed text is parsed strictly, so a comment or trailing comma goes to the library and gets its refusal; the shown
    // value is source text, read leniently like the reader's default, since it may hold comments.
    private static bool SameJson(string text, string? shown)
    {
        if (shown is null)
        {
            return false;
        }

        try
        {
            using var typed = JsonDocument.Parse(text);
            using var current = JsonDocument.Parse(shown, LenientJson);
            return JsonElement.DeepEquals(typed.RootElement, current.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Not one JSON value, or a string with an unpaired surrogate escape, which has no text to compare: the library
            // decides.
            return false;
        }
    }

    private void SetEditOutcome(TokenError? error, string? message)
    {
        if (!ReferenceEquals(EditError, error))
        {
            EditError = error;
            OnPropertyChanged(nameof(EditError));
        }

        if (!string.Equals(EditMessage, message, StringComparison.Ordinal))
        {
            EditMessage = message;
            OnPropertyChanged(nameof(EditMessage));
        }
    }

    private void OnPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

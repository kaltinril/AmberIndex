using System;
using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <content>
/// Typed value edits and the selection's metadata and structure edits, each through the library's own edit so the
/// document changes only where the edit does; a refused edit shows the library's error and changes nothing.
/// </content>
public sealed partial class EditorViewModel
{
    private const string NoValueMessage = "The selection has no value to edit: select a token written in the file.";
    private const string TypeMember = "$type";
    private const string DescriptionMember = "$description";
    private const string DeprecatedMember = "$deprecated";

    /// <summary>
    /// Edits the selected token's value with one of the library's typed values, through the matching
    /// <see cref="TokenDocument"/> <c>SetValue</c> overload, which rewrites only the parts of the value that change.
    /// </summary>
    /// <param name="value">
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="int"/>, <see cref="long"/> or <see cref="ulong"/> for a
    /// <c>number</c> token, or a <see cref="TokenColor"/>, <see cref="TokenDimension"/>, <see cref="TokenDuration"/>,
    /// <see cref="TokenFontFamily"/>, <see cref="TokenFontWeight"/>, <see cref="TokenCubicBezier"/>,
    /// <see cref="TokenStrokeStyle"/>, <see cref="TokenBorder"/>, <see cref="TokenShadow"/>, <see cref="TokenGradient"/>,
    /// <see cref="TokenTransition"/> or <see cref="TokenTypography"/>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the edit applied, or <paramref name="value"/> is the value <see cref="TokenDetails.TypedValue"/>
    /// shows, which changes nothing; <see langword="false"/> when it was refused, with <see cref="EditMessage"/> (and, for a
    /// refusal by the library, <see cref="EditError"/>) saying why and the document unchanged: a value of any other kind, a
    /// default value the library cannot write, or one the token's type does not take.
    /// </returns>
    /// <remarks>
    /// As for <see cref="EditValue"/>, applying the value an alias resolves to keeps the alias. A number is compared with the
    /// resolved <see cref="double"/>: a <see cref="float"/> as that <see cref="double"/> rounded to a <see cref="float"/>, and a
    /// <see cref="long"/> or <see cref="ulong"/> only within the integers a <see cref="double"/> holds exactly.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The selection has no value to edit: nothing, a group, or a token inherited through <c>$extends</c>.
    /// </exception>
    public bool EditTypedValue(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (ValueEditKind == ValueEditKind.None)
        {
            throw new InvalidOperationException(NoValueMessage);
        }

        return EditTypedValueAt(selectedNode!, value, Details);
    }

    /// <summary>
    /// Edits the value of the token at <paramref name="path"/>, selected or not, as <see cref="EditTypedValue(object)"/>
    /// edits the selection's, keeping the selection: for a form editor that commits when it loses the keyboard, after the
    /// user may already have selected another token.
    /// </summary>
    /// <param name="path">The dot path of the token the value was edited for.</param>
    /// <param name="value">As for <see cref="EditTypedValue(object)"/>.</param>
    /// <returns>
    /// As for <see cref="EditTypedValue(object)"/>; also <see langword="false"/>, with <see cref="EditMessage"/> saying why,
    /// when no token written in the file has the path any more (it was renamed, moved or deleted), or it is a group or a
    /// token inherited through <c>$extends</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public bool EditTypedValue(string path, object value)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(value);
        OpenDocument();
        if (!nodes.TryGetValue(path, out var node) || node.IsGroup || node.IsInherited || !tokens.TryGetInfo(path, out var info))
        {
            SetEditOutcome(null, $"No token written in the file has the path {path} any more: it was renamed, moved or deleted, or it is a group or inherited through $extends.");
            return false;
        }

        var shown = ReferenceEquals(node, selectedNode) ? Details : TokenDetails.Describe(tokens, info, [], references, ownTypeOf: null, layer: null, overridden: []);
        return EditTypedValueAt(node, value, shown);
    }

    private bool EditTypedValueAt(TokenNodeViewModel node, object value, TokenDetails? shown)
    {
        var path = node.Path;
        var document = LayerOf(node).Document;
        Func<TokenEditResult>? edit = value switch
        {
            double number => () => document.SetValue(path, number),
            float number => () => document.SetValue(path, number),
            int number => () => document.SetValue(path, number),
            long number => () => document.SetValue(path, number),
            ulong number => () => document.SetValue(path, number),
            TokenColor typed => () => document.SetValue(path, typed),
            TokenDimension typed => () => document.SetValue(path, typed),
            TokenDuration typed => () => document.SetValue(path, typed),
            TokenFontFamily typed => () => document.SetValue(path, typed),
            TokenFontWeight typed => () => document.SetValue(path, typed),
            TokenCubicBezier typed => () => document.SetValue(path, typed),
            TokenStrokeStyle typed => () => document.SetValue(path, typed),
            TokenBorder typed => () => document.SetValue(path, typed),
            TokenShadow typed => () => document.SetValue(path, typed),
            TokenGradient typed => () => document.SetValue(path, typed),
            TokenTransition typed => () => document.SetValue(path, typed),
            TokenTypography typed => () => document.SetValue(path, typed),
            _ => null,
        };

        if (edit is null)
        {
            SetEditOutcome(null, $"A {value.GetType().Name} is not a token value: use a number or one of the library's token value types, such as TokenColor or TokenDimension.");
            return false;
        }

        if (SameTypedValue(value, shown))
        {
            return Unchanged();
        }

        TokenEditResult result;
        stepSelectionAfter = path;
        try
        {
            result = Edit(EditVerb + path, edit, path);
        }
        catch (ArgumentException exception)
        {
            // The library throws, changing nothing, for a default value no file can hold (a shadow with no shadows).
            stepSelectionAfter = null;
            SetEditOutcome(null, exception.Message);
            return false;
        }

        return ValueEdited(result);
    }

    private static bool SameTypedValue(object value, TokenDetails? shown)
    {
        if (shown?.TypedValue is not { } current)
        {
            return false;
        }

        if (shown.Number is { } number)
        {
            return value switch
            {
                double typed => typed == number,
                float typed => (float)number == typed,
                int typed => typed == number,
                long typed => typed is >= -MaxExactInteger and <= MaxExactInteger && typed == number,
                ulong typed => typed <= MaxExactInteger && typed == number,
                _ => false,
            };
        }

        return value.Equals(current);
    }

    /// <summary>
    /// Sets, replaces or removes the selected token's or group's <c>$description</c> through the library. In a stack a
    /// token's is edited in the layer that defines the token, and a group's in the layer that writes the one shown.
    /// </summary>
    /// <param name="description">The text; <see langword="null"/> or empty removes the description.</param>
    /// <returns>
    /// <see langword="true"/> when it applied (or changed nothing); <see langword="false"/> when the library refused, with
    /// <see cref="EditError"/> and <see cref="EditMessage"/> saying why and the document unchanged.
    /// </returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetDescription(string? description) =>
        EditSelected("edit description of ", DescriptionMember, (document, path) => document.SetDescription(path, NullIfEmpty(description)));

    /// <summary>
    /// Sets, replaces or removes the <c>$description</c> of the token or group at <paramref name="path"/>, selected or not,
    /// keeping the selection and the expansion: for a box that commits when it loses the keyboard, after the user may
    /// already have selected another row. The undo step selects the edited token or group.
    /// </summary>
    /// <param name="path">The dot path of the token or group the description was typed for.</param>
    /// <param name="description">The text; <see langword="null"/> or empty removes the description.</param>
    /// <returns>
    /// As for <see cref="SetDescription(string?)"/>; also <see langword="false"/>, with <see cref="EditMessage"/> saying
    /// why, when no token or group has the path any more.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public bool SetDescription(string path, string? description) =>
        EditAt(path, "edit description of ", DescriptionMember, (document, at) => document.SetDescription(at, NullIfEmpty(description)));

    /// <summary>
    /// Marks the token or group at <paramref name="path"/> deprecated or not, selected or not, as
    /// <see cref="SetDescription(string, string?)"/> edits a description.
    /// </summary>
    /// <param name="path">The dot path of the token or group.</param>
    /// <param name="deprecated">Whether it is deprecated.</param>
    /// <param name="reason">The reason; <see langword="null"/> or empty writes <c>"$deprecated": true</c>.</param>
    /// <returns>As for <see cref="SetDescription(string, string?)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public bool SetDeprecated(string path, bool deprecated, string? reason) =>
        EditAt(
            path,
            deprecated ? "deprecate " : "undeprecate ",
            DeprecatedMember,
            (document, at) => document.SetDeprecated(at, deprecated, deprecated ? NullIfEmpty(reason) : null));

    /// <summary>
    /// Renames the token or group at <paramref name="path"/>, selected or not, through the library's
    /// <see cref="TokenSet.Rename"/>, keeping the selection (under its new path when it was the renamed item or inside it).
    /// </summary>
    /// <param name="path">The dot path of the token or group the name was typed for.</param>
    /// <param name="newName">The new name.</param>
    /// <returns>As for <see cref="RenameSelected"/>; also <see langword="false"/> when no token or group has the path any more.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="newName"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No file is open.</exception>
    public bool Rename(string path, string newName)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(newName);
        OpenDocument();
        if (!nodes.ContainsKey(path))
        {
            SetEditOutcome(null, Gone(path));
            return false;
        }

        var dot = path.LastIndexOf('.');
        var newPath = dot < 0 ? newName : path[..(dot + 1)] + newName;
        var selected = selectedNode?.Path;
        var keep = selected is null ? null
            : selected == path ? newPath
            : selected.StartsWith(path + ".", StringComparison.Ordinal) ? newPath + selected[path.Length..]
            : selected;
        return Structural("rename " + path, () => tokens.Rename(path, newName), keep, fallbackPath: null, ExpandedPathsMoved(path, newPath), path, newPath);
    }

    /// <summary>
    /// Sets the selected token's own <c>$type</c> and its <c>$value</c> as one edit through the library's
    /// <see cref="TokenDocument.SetTypeAndValue"/>, so it can take a type its current value does not fit; one undo step.
    /// </summary>
    /// <param name="type">The type; <see langword="null"/> or empty removes the token's own type.</param>
    /// <param name="valueJson">One JSON value for the new type.</param>
    /// <returns>As for <see cref="SetDescription(string?)"/>; refused, for example, when the value does not fit the type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="valueJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetTypeAndValue(string? type, string valueJson)
    {
        ArgumentNullException.ThrowIfNull(valueJson);
        return EditSelected("change type of ", TypeMember, (document, path) => document.SetTypeAndValue(path, NullIfEmpty(type), valueJson));
    }

    /// <summary>Sets, replaces or removes the selected token's or group's own <c>$type</c> through the library.</summary>
    /// <param name="type">The type, such as <c>number</c>; <see langword="null"/> or empty removes the token's or group's own type.</param>
    /// <returns>As for <see cref="SetDescription(string?)"/>; refused, for example, when the type does not fit the value.</returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetType(string? type) =>
        EditSelected("change type of ", TypeMember, (document, path) => document.SetType(path, NullIfEmpty(type)));

    /// <summary>Marks the selected token or group deprecated, with or without a reason, or removes its <c>$deprecated</c>.</summary>
    /// <param name="deprecated">Whether it is deprecated; <see langword="false"/> removes <c>$deprecated</c>, whatever <paramref name="reason"/> says.</param>
    /// <param name="reason">The reason; <see langword="null"/> or empty writes <c>"$deprecated": true</c>.</param>
    /// <returns>As for <see cref="SetDescription(string?)"/>.</returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetDeprecated(bool deprecated, string? reason) =>
        EditSelected(
            deprecated ? "deprecate " : "undeprecate ",
            DeprecatedMember,
            (document, path) => document.SetDeprecated(path, deprecated, deprecated ? NullIfEmpty(reason) : null));

    /// <summary>Makes the selected token's value an alias of another token through the library's <see cref="TokenDocument.SetAlias"/>.</summary>
    /// <param name="targetPath">The dot path of the token the alias names, such as <c>Base.Speed</c>; written as <c>"{Base.Speed}"</c>.</param>
    /// <returns>
    /// As for <see cref="SetDescription(string?)"/>; refused, for example, when no token has the path, the alias would close a cycle
    /// or name a token of another type than the selected token's own (see <see cref="GetAliasCandidates"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="targetPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetAlias(string targetPath)
    {
        ArgumentNullException.ThrowIfNull(targetPath);
        return EditSelected("set alias of ", groupMember: null, (document, path) => document.SetAlias(path, targetPath));
    }

    /// <summary>
    /// Replaces the selected token's alias (or whole-value <c>$ref</c>, whose member becomes a <c>$value</c>) with the value
    /// it resolves to, as the token at the end of the chain writes it, through the library's
    /// <see cref="TokenDocument.SetTypeAndValue"/>; a token typed only through its reference gets that type written too.
    /// One undo step.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the value was written; <see langword="false"/> when the value is not a reference or does
    /// not resolve, or the library refused, with <see cref="EditMessage"/> saying why and the document unchanged.
    /// </returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool DetachAlias()
    {
        var (layer, node) = SelectedOrThrow();
        var path = node.Path;
        if (node.IsInherited || Details is not { Uses.Count: > 0 } details || !tokens.TryGetRaw(path, out var resolved))
        {
            SetEditOutcome(null, "Only a token whose value is an alias that resolves can be detached into the value it resolves to.");
            return false;
        }

        // A token typed only through its reference gets that type written with the value, so it keeps it.
        var json = resolved.GetRawText();
        var type = details.OwnType ?? (GroupType(node) is null ? details.Type : null);
        return Structural("detach alias of " + path, () => layer.Document.SetTypeAndValue(path, type, json), path, fallbackPath: null, ExpandedPaths());
    }

    // The type a token takes from the groups above it, or null.
    private static string? GroupType(TokenNodeViewModel node)
    {
        for (var group = node.Parent; group is not null; group = group.Parent)
        {
            if (group.Type is { } type)
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>
    /// Moves the selected token or group into another group through the library's <see cref="TokenSet.Move"/>, which
    /// rewrites every alias, <c>$ref</c> and <c>$extends</c> that names it or anything in it, and selects it in its new
    /// group.
    /// </summary>
    /// <param name="newParentPath">The dot path of the group it moves into; the empty string moves it to the top level.</param>
    /// <returns>
    /// <see langword="true"/> when it moved, or is already in that group; <see langword="false"/> when the library refused,
    /// for example because the group has a member of that name or the item would lose its type, with
    /// <see cref="EditError"/> and <see cref="EditMessage"/> saying why and the document unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="newParentPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool MoveSelected(string newParentPath)
    {
        ArgumentNullException.ThrowIfNull(newParentPath);
        var (_, node) = SelectedOrThrow();
        var oldPath = node.Path;
        var newPath = newParentPath.Length == 0 ? node.Name : newParentPath + "." + node.Name;
        return Structural("move " + oldPath, () => tokens.Move(oldPath, newParentPath), newPath, fallbackPath: null, ExpandedPathsMoved(oldPath, newPath));
    }

    /// <summary>
    /// Returns where <see cref="MoveSelected"/> can move the selection: the empty string for the top level, then every
    /// group in document order, except the selection, the groups inside it and the group it is in.
    /// </summary>
    /// <returns>The group paths; empty when nothing is selected.</returns>
    public IReadOnlyList<string> GetMoveTargets()
    {
        if (selectedNode is not { } node)
        {
            return [];
        }

        var parent = node.Parent?.Path ?? string.Empty;
        var inside = node.Path + ".";
        var targets = new List<string>();
        if (parent.Length > 0)
        {
            targets.Add(string.Empty);
        }

        foreach (var group in orderedNodes)
        {
            if (group.IsGroup && group.Path != node.Path && group.Path != parent && !group.Path.StartsWith(inside, StringComparison.Ordinal))
            {
                targets.Add(group.Path);
            }
        }

        return targets;
    }

    /// <summary>
    /// Copies the selected token or group into its group right after it through the library's
    /// <see cref="TokenDocument.Duplicate"/>, named <c>&lt;name&gt; copy</c> (then <c>copy 2</c>, <c>copy 3</c>), and selects
    /// the copy. One undo step. In a stack the copy goes into the layer that defines the original; a group more than one
    /// layer writes is refused, since a copy in one file would miss the parts the others write.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the copy was added; <see langword="false"/> when it was refused, with
    /// <see cref="EditMessage"/> (and, for a refusal by the library, <see cref="EditError"/>) saying why and the document
    /// unchanged.
    /// </returns>
    /// <remarks>
    /// The copy is the member's text written again verbatim: <c>$extensions</c>, <c>$extends</c>, unknown members,
    /// comments inside it and number text are kept, and its aliases keep naming what they named. A token or group that
    /// exists only through <c>$extends</c> has no text in the file to copy, so it is refused.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool DuplicateSelected()
    {
        var (layer, node) = SelectedOrThrow();
        if (node.IsInherited)
        {
            SetEditOutcome(null, "Inherited through $extends: duplicate the token or group it comes from.");
            return false;
        }

        if (node.IsGroup && LayersWriting(node) is { Count: > 1 } writers)
        {
            SetEditOutcome(null, node.Path + " is written in " + JoinNames(writers)
                + "; a copy would miss the parts in the other files. Duplicate its tokens one by one, or make the group in one file.");
            return false;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sibling in node.Parent?.Children ?? roots)
        {
            names.Add(sibling.Name);
        }

        // A copied $root becomes an ordinary token, as the library writes it, so it is named after "root".
        var stem = node.Name == "$root" ? "root" : node.Name;
        var name = stem + " copy";
        for (var number = 2; names.Contains(name); number++)
        {
            name = stem + " copy " + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var copyPath = node.Parent is { } parent ? parent.Path + "." + name : name;
        return Structural("duplicate " + node.Path, () => layer.Document.Duplicate(node.Path, name), copyPath, fallbackPath: null, ExpandedPaths());
    }

    // The layers whose text makes up the group shown, base first: the defining one and those below it that write it as a
    // group, down to one that writes a token there, which the group replaces whole.
    private List<EditorLayer> LayersWriting(TokenNodeViewModel group)
    {
        var writers = new List<EditorLayer>();
        for (var i = group.LayerIndex; i >= 0; i--)
        {
            if (layers[i].TryGetWritten(group.Path, out var written))
            {
                if (WrittenJson.TokenValue(written) is not null)
                {
                    break;
                }

                writers.Insert(0, layers[i]);
            }
        }

        return writers;
    }

    private static string JoinNames(List<EditorLayer> named)
    {
        var text = new System.Text.StringBuilder(named[0].FileName);
        for (var i = 1; i < named.Count; i++)
        {
            text.Append(i == named.Count - 1 ? " and " : ", ").Append(named[i].FileName);
        }

        return text.ToString();
    }

    private bool EditAt(string path, string verb, string groupMember, Func<TokenDocument, string, TokenEditResult> edit)
    {
        ArgumentNullException.ThrowIfNull(path);
        OpenDocument();
        if (!nodes.TryGetValue(path, out var node))
        {
            SetEditOutcome(null, Gone(path));
            return false;
        }

        var document = LayerOf(node, groupMember).Document;
        return Structural(verb + path, () => edit(document, path), selectedNode?.Path, fallbackPath: null, ExpandedPaths(), path, path);
    }

    private static string Gone(string path) =>
        $"No token or group has the path {path} any more: it was renamed, moved or deleted, so the change was not written.";

    // groupMember is the member the edit writes, which says which layer of a group to write it in (LayerOf).
    private bool EditSelected(string verb, string? groupMember, Func<TokenDocument, string, TokenEditResult> edit)
    {
        var (_, node) = SelectedOrThrow();
        var path = node.Path;
        var document = LayerOf(node, groupMember).Document;
        return Structural(verb + path, () => edit(document, path), path, fallbackPath: null, ExpandedPaths());
    }
}

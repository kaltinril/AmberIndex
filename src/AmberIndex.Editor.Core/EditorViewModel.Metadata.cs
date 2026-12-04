using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <content>
/// Typed value edits and the selection's metadata and structure edits, each through the library's own edit so the
/// document changes only where the edit does; a refused edit shows the library's error and changes nothing.
/// </content>
public sealed partial class EditorViewModel
{
    private const string NoValueMessage = "The selection has no value to edit: select a token written in the file.";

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
        if (ValueEditKind == ValueEditKind.None || Document is not { } document)
        {
            throw new InvalidOperationException(NoValueMessage);
        }

        var path = selectedNode!.Path;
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

        if (SameTypedValue(value, Details))
        {
            return Unchanged();
        }

        TokenEditResult result;
        try
        {
            result = Edit(EditVerb + path, edit);
        }
        catch (ArgumentException exception)
        {
            // The library throws, changing nothing, for a default value no file can hold (a shadow with no shadows).
            SetEditOutcome(null, exception.Message);
            return false;
        }

        return ValueEdited(result, path);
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

    /// <summary>Sets, replaces or removes the selected token's or group's <c>$description</c> through the library.</summary>
    /// <param name="description">The text; <see langword="null"/> or empty removes the description.</param>
    /// <returns>
    /// <see langword="true"/> when it applied (or changed nothing); <see langword="false"/> when the library refused, with
    /// <see cref="EditError"/> and <see cref="EditMessage"/> saying why and the document unchanged.
    /// </returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetDescription(string? description) =>
        EditSelected("edit description of ", (document, path) => document.SetDescription(path, NullIfEmpty(description)));

    /// <summary>Sets, replaces or removes the selected token's or group's own <c>$type</c> through the library.</summary>
    /// <param name="type">The type, such as <c>number</c>; <see langword="null"/> or empty removes the token's or group's own type.</param>
    /// <returns>As for <see cref="SetDescription"/>; refused, for example, when the type does not fit the value.</returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetType(string? type) =>
        EditSelected("change type of ", (document, path) => document.SetType(path, NullIfEmpty(type)));

    /// <summary>Marks the selected token or group deprecated, with or without a reason, or removes its <c>$deprecated</c>.</summary>
    /// <param name="deprecated">Whether it is deprecated; <see langword="false"/> removes <c>$deprecated</c>, whatever <paramref name="reason"/> says.</param>
    /// <param name="reason">The reason; <see langword="null"/> or empty writes <c>"$deprecated": true</c>.</param>
    /// <returns>As for <see cref="SetDescription"/>.</returns>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetDeprecated(bool deprecated, string? reason) =>
        EditSelected(
            deprecated ? "deprecate " : "undeprecate ",
            (document, path) => document.SetDeprecated(path, deprecated, deprecated ? NullIfEmpty(reason) : null));

    /// <summary>Makes the selected token's value an alias of another token through the library's <see cref="TokenDocument.SetAlias"/>.</summary>
    /// <param name="targetPath">The dot path of the token the alias names, such as <c>Base.Speed</c>; written as <c>"{Base.Speed}"</c>.</param>
    /// <returns>
    /// As for <see cref="SetDescription"/>; refused, for example, when no token has the path, the alias would close a cycle
    /// or name a token of another type than the selected token's own (see <see cref="GetAliasCandidates"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="targetPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool SetAlias(string targetPath)
    {
        ArgumentNullException.ThrowIfNull(targetPath);
        return EditSelected("set alias of ", (document, path) => document.SetAlias(path, targetPath));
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
    /// Copies the selected token or group into its group right after it, named <c>&lt;name&gt; copy</c> (then
    /// <c>copy 2</c>, <c>copy 3</c>), and selects the copy. One undo step.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the copy was added; <see langword="false"/> when it was refused, with
    /// <see cref="EditMessage"/> (and, for a refusal by the library, <see cref="EditError"/>) saying why and the document
    /// unchanged.
    /// </returns>
    /// <remarks>
    /// A token's copy has its <c>$value</c> text as written, aliases included, and its own <c>$type</c>,
    /// <c>$description</c> and <c>$deprecated</c>. A group's copy has the same members and copies of every token and group
    /// written in it. The library's edits cannot write <c>$extensions</c>, <c>$extends</c> or unknown members, so the copy
    /// has none of them; a token or group that exists only through <c>$extends</c> is not copied.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Nothing is selected.</exception>
    public bool DuplicateSelected()
    {
        var (document, node) = SelectedOrThrow();
        if (node.IsInherited)
        {
            SetEditOutcome(null, "Inherited through $extends: duplicate the token or group it comes from.");
            return false;
        }

        var siblings = node.Parent?.Children ?? roots;
        var names = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        var seen = false;
        foreach (var sibling in siblings)
        {
            names.Add(sibling.Name);
            seen |= ReferenceEquals(sibling, node);
            if (!seen && !sibling.IsInherited)
            {
                index++;
            }
        }

        var name = node.Name + " copy";
        for (var number = 2; names.Contains(name); number++)
        {
            name = node.Name + " copy " + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var copyPath = node.Parent is { } parent ? parent.Path + "." + name : name;
        using var written = WrittenJson.Parse(document);
        if (written is null || !WrittenJson.TryFind(written.RootElement, node.Path, out var element))
        {
            SetEditOutcome(null, "The file's text could not be read to copy it: fix the problems listed for it first.");
            return false;
        }

        return Structural(
            "duplicate " + node.Path,
            () => node.IsGroup ? CopyGroup(document, element, copyPath, index + 1) : CopyToken(document, element, copyPath, index + 1),
            copyPath,
            fallbackPath: null,
            ExpandedPaths());
    }

    private bool EditSelected(string verb, Func<TokenDocument, string, TokenEditResult> edit)
    {
        var (document, node) = SelectedOrThrow();
        var path = node.Path;
        return Structural(verb + path, () => edit(document, path), path, fallbackPath: null, ExpandedPaths());
    }

    private static TokenEditResult CopyToken(TokenDocument document, JsonElement token, string copyPath, int? index)
    {
        var type = WrittenJson.OwnString(token, "$type");
        var description = WrittenJson.OwnString(token, "$description");
        var value = token.TryGetProperty("$value", out var written) ? written.GetRawText() : "null";
        var result = index is { } at
            ? document.AddToken(copyPath, type, value, description, at)
            : document.AddToken(copyPath, type, value, description);
        return result.Applied ? CopyDeprecated(document, token, copyPath) ?? result : result;
    }

    // The copy is created at its place through a placeholder token, since only a token add takes a position, and the
    // placeholder is deleted once the group's members are written.
    private static TokenEditResult CopyGroup(TokenDocument document, JsonElement group, string copyPath, int index)
    {
        var placeholder = "placeholder";
        for (var number = 2; group.TryGetProperty(placeholder, out _); number++)
        {
            placeholder = "placeholder" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var placeholderPath = copyPath + "." + placeholder;
        var result = document.AddToken(placeholderPath, "number", "0", null, index);
        if (!result.Applied)
        {
            return result;
        }

        result = CopyMembers(document, group, copyPath, result);
        return result.Applied ? document.Delete(placeholderPath) : result;
    }

    private static TokenEditResult CopyMembers(TokenDocument document, JsonElement group, string copyPath, TokenEditResult result)
    {
        // The group's own type comes first: the tokens copied into it may take their type from it.
        if (WrittenJson.OwnString(group, "$type") is { } type && !(result = document.SetType(copyPath, type)).Applied)
        {
            return result;
        }

        if (WrittenJson.OwnString(group, "$description") is { } description && !(result = document.SetDescription(copyPath, description)).Applied)
        {
            return result;
        }

        if (CopyDeprecated(document, group, copyPath) is { Applied: false } refused)
        {
            return refused;
        }

        foreach (var member in group.EnumerateObject())
        {
            // Other $ members are the group's own properties; a member that is not an object is a note.
            if ((member.Name.StartsWith('$') && member.Name != "$root") || member.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var path = copyPath + "." + member.Name;
            if (member.Value.TryGetProperty("$value", out _))
            {
                result = CopyToken(document, member.Value, path, index: null);
            }
            else if ((result = document.AddGroup(path)).Applied)
            {
                result = CopyMembers(document, member.Value, path, result);
            }

            if (!result.Applied)
            {
                return result;
            }
        }

        return result;
    }

    private static TokenEditResult? CopyDeprecated(TokenDocument document, JsonElement item, string copyPath)
    {
        if (!item.TryGetProperty("$deprecated", out var deprecated))
        {
            return null;
        }

        return deprecated.ValueKind switch
        {
            JsonValueKind.True => document.SetDeprecated(copyPath, true, null),
            JsonValueKind.String => document.SetDeprecated(copyPath, true, deprecated.GetString()),
            _ => null,
        };
    }
}

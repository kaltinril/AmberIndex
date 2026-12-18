namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Threading;

/// <content>
/// What the inspector card shows and edits for the selection: its name, type, value in words, alias, description,
/// deprecation and references. The fields start from the selection each time it (or its state) changes; each commits
/// its own edit.
/// </content>
public sealed partial class MainViewModel
{
    private string descriptionText = string.Empty;
    private string deprecationReasonText = string.Empty;
    private bool isDeprecatedChecked;
    private IReadOnlyList<TypeChoice> typeChoices = [];
    private TypeChoice? selectedTypeChoice;
    private IReadOnlyList<ReferenceRow> usesRows = [];
    private IReadOnlyList<ReferenceRow> usedByRows = [];
    private bool loadingInspector;
    private string? loadedPath;
    private string loadedDescription = string.Empty;
    private string loadedReason = string.Empty;
    private string? namePath;
    private string loadedName = string.Empty;

    /// <summary>Gets whether a token is selected.</summary>
    public bool IsTokenSelected => Editor.Details is { IsGroup: false };

    /// <summary>Gets whether a group is selected.</summary>
    public bool IsGroupSelected => Editor.Details is { IsGroup: true };

    /// <summary>Gets the inspector's kind label: <c>TOKEN</c> or <c>GROUP</c>.</summary>
    public string InspectorKind => IsGroupSelected ? "GROUP" : "TOKEN";

    /// <summary>Gets whether the selected token's value is an alias (or a whole-value <c>$ref</c>).</summary>
    public bool IsAliasValue => Editor.Details is { IsGroup: false, Uses.Count: > 0 };

    /// <summary>Gets the alias as written, such as <c>{Enemy.Speed}</c>, or the path a <c>$ref</c> names.</summary>
    public string AliasTargetText => Editor.Details?.Alias ?? (Editor.Details?.Uses is [var first, ..] ? "{" + first.Path + "}" : string.Empty);

    /// <summary>Gets the value the alias resolves to, in words.</summary>
    public string ResolvedValueText => ValueSummary.Format(Editor.Details?.Type, Editor.Details?.Value);

    /// <summary>Gets the selected token's value in words, for a value with no form editor.</summary>
    public string ValueSummaryText => ValueSummary.Format(Editor.Details?.Type, Editor.Details?.ValueJson ?? Editor.Details?.Value);

    /// <summary>Gets whether the alias names a token that exists, so Go to target has somewhere to go.</summary>
    public bool CanGoToAliasTarget => Editor.Details?.Uses is [{ Exists: true }, ..];

    /// <summary>Gets whether the alias can be detached: it is written in the file and resolves to a value.</summary>
    public bool CanDetach => IsAliasValue && Editor.Details is { IsInherited: false, Value: not null };

    /// <summary>Gets whether the selected token's literal value can become an alias (written in the file, not one already).</summary>
    public bool CanMakeAlias => Editor.Details is { IsGroup: false, IsInherited: false } && !IsAliasValue;

    /// <summary>Gets whether the selection's own fields can be edited (it is written in the file, not inherited).</summary>
    public bool CanEditSelection => Editor.Details is { IsInherited: false };

    /// <summary>Gets how many tokens the selected group holds, in words.</summary>
    public string GroupTokenCountText => Editor.SelectedNode is { IsGroup: true } group
        ? group.TokenCount == 1 ? "1 token" : group.TokenCount.ToString(CultureInfo.CurrentCulture) + " tokens"
        : string.Empty;

    /// <summary>Gets or sets the description box's text; committed by <see cref="CommitDescription"/>.</summary>
    public string DescriptionText
    {
        get => descriptionText;
        set => Set(ref descriptionText, value ?? string.Empty, nameof(DescriptionText));
    }

    /// <summary>Gets or sets whether the selection is deprecated; setting it writes or removes <c>$deprecated</c>.</summary>
    public bool IsDeprecatedChecked
    {
        get => isDeprecatedChecked;
        set
        {
            if (isDeprecatedChecked == value)
            {
                return;
            }

            isDeprecatedChecked = value;
            OnPropertyChanged(nameof(IsDeprecatedChecked));
            if (!loadingInspector && Editor.SelectedNode is not null && !SetDeprecated(value, DeprecationReasonText))
            {
                Dispatcher.UIThread.Post(LoadInspector);
            }
        }
    }

    /// <summary>Gets or sets the deprecation reason box's text; committed by <see cref="CommitDeprecationReason"/>.</summary>
    public string DeprecationReasonText
    {
        get => deprecationReasonText;
        set => Set(ref deprecationReasonText, value ?? string.Empty, nameof(DeprecationReasonText));
    }

    /// <summary>Gets the type dropdown's choices: inherit (or no type), the official types, and an unofficial type in use.</summary>
    public IReadOnlyList<TypeChoice> TypeChoices => typeChoices;

    /// <summary>Gets or sets the type dropdown's choice; choosing another writes it with the library's <c>SetType</c>.</summary>
    public TypeChoice? SelectedTypeChoice
    {
        get => selectedTypeChoice;
        set
        {
            if (value is null || value == selectedTypeChoice)
            {
                return;
            }

            selectedTypeChoice = value;
            OnPropertyChanged(nameof(SelectedTypeChoice));
            if (!loadingInspector && Editor.SelectedNode is not null && value.Value != Editor.Details?.OwnType)
            {
                _ = ChangeTypeAsync(value);
            }
        }
    }

    /// <summary>Gets the alias chain from the selected token to its final value, each step one row.</summary>
    public IReadOnlyList<ReferenceRow> UsesRows => usesRows;

    /// <summary>Gets the tokens that use the selection, each one row.</summary>
    public IReadOnlyList<ReferenceRow> UsedByRows => usedByRows;

    /// <summary>Gets whether the selected token's value is a reference.</summary>
    public bool HasUses => usesRows.Count > 0;

    /// <summary>Gets whether any token uses the selection.</summary>
    public bool HasUsedBy => usedByRows.Count > 0;

    /// <summary>Gets whether the references section has anything to show.</summary>
    public bool HasReferences => HasUses || HasUsedBy;

    /// <summary>Writes the description box's text when it differs from the file's.</summary>
    /// <returns>Whether the file has the box's description afterwards.</returns>
    public bool CommitDescription()
    {
        if (loadingInspector || Editor.Details is not { } details || descriptionText == (details.Description ?? string.Empty))
        {
            return true;
        }

        MessageAt(add: false);
        return Edited(Editor.SetDescription(descriptionText));
    }

    /// <summary>
    /// Writes a description typed for the token or group at <paramref name="path"/>, which may no longer be the selection
    /// (the box commits when it loses the keyboard, after another row was clicked); the selection and the expansion stay as
    /// they are. A path no token or group has any more is said in a warning toast.
    /// </summary>
    /// <returns>Whether the file has the description afterwards.</returns>
    public bool CommitDescriptionAt(string path, string text)
    {
        if (Editor.Document is null || (path == Editor.Details?.Path && (Editor.Details.Description ?? string.Empty) == text))
        {
            return true;
        }

        MessageAt(add: false);
        return Edited(Editor.SetDescription(path, text));
    }

    /// <summary>Puts the file's description back into the box.</summary>
    public void RevertDescription()
    {
        descriptionText = Editor.Details?.Description ?? string.Empty;
        OnPropertyChanged(nameof(DescriptionText));
    }

    /// <summary>Puts the file's deprecation reason back into the box.</summary>
    public void RevertDeprecationReason()
    {
        deprecationReasonText = Editor.Details?.DeprecationReason ?? string.Empty;
        OnPropertyChanged(nameof(DeprecationReasonText));
    }

    /// <summary>Puts the selection's name back into the name box.</summary>
    public void RevertName()
    {
        RenameText = Editor.SelectedNode?.Name ?? string.Empty;
        OnPropertyChanged(nameof(RenameText));
    }

    // The name box keeps a name typed and not yet written while the same token is shown, as the description box does.
    private void LoadName()
    {
        var node = Editor.SelectedNode;
        var name = node?.Name ?? string.Empty;
        if (node?.Path != namePath || RenameText == loadedName)
        {
            RenameText = name;
        }

        namePath = node?.Path;
        loadedName = name;
    }

    /// <summary>Writes the reason box's text when the selection is deprecated and the reason differs from the file's.</summary>
    /// <returns>Whether the file has the box's reason afterwards.</returns>
    public bool CommitDeprecationReason()
    {
        if (loadingInspector || Editor.Details is not { IsDeprecated: true } details || deprecationReasonText == (details.DeprecationReason ?? string.Empty))
        {
            return true;
        }

        return SetDeprecated(true, deprecationReasonText);
    }

    /// <summary>Writes a deprecation reason typed for the token or group at <paramref name="path"/>, as <see cref="CommitDescriptionAt"/> does.</summary>
    /// <returns>Whether the file has the reason afterwards.</returns>
    public bool CommitDeprecationReasonAt(string path, string text)
    {
        if (Editor.Document is null || (path == Editor.Details?.Path && (Editor.Details is not { IsDeprecated: true } shown || (shown.DeprecationReason ?? string.Empty) == text)))
        {
            return true;
        }

        MessageAt(add: false);
        return Edited(Editor.SetDeprecated(path, true, text));
    }

    /// <summary>
    /// Renames the token or group at <paramref name="path"/> to a name typed for it, as <see cref="CommitDescriptionAt"/>
    /// does. When the rename rewrites references elsewhere, the prompt lists them first and the rename waits for Apply;
    /// Cancel puts the name back into the name box.
    /// </summary>
    /// <returns>Whether it has the name afterwards.</returns>
    public async Task<bool> RenameAtAsync(string path, string newName)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(newName);
        var dot = path.LastIndexOf('.');
        if (Editor.Document is null || (dot < 0 ? path : path[(dot + 1)..]) == newName)
        {
            return true;
        }

        // The box that asked loses the keyboard to the prompt and commits again; one question at a time.
        if (IsPromptOpen)
        {
            return false;
        }

        var newPath = dot < 0 ? newName : path[..(dot + 1)] + newName;
        if (!await ConfirmRewritesAsync(Editor.PreviewRename(path, newName), "Rename " + path + " to " + newPath + "?").ConfigureAwait(true))
        {
            if (Editor.SelectedNode?.Path == path)
            {
                RevertName();
            }

            return false;
        }

        MessageAt(add: false);
        var applied = Edited(Editor.Rename(path, newName));
        if (applied)
        {
            Renamed?.Invoke(this, new RenamedEventArgs(path, newPath));
        }

        return applied;
    }

    /// <summary>Raised after a rename by path, so a box that started editing the old path follows the item to its new one.</summary>
    public event EventHandler<RenamedEventArgs>? Renamed;

    /// <summary>Returns the tokens the selected token may alias, best match first, for the inspector's alias picker.</summary>
    /// <param name="query">The search text.</param>
    public IReadOnlyList<AliasCandidate> GetAliasCandidates(string? query)
    {
        var nodes = Editor.GetAliasCandidates(query);
        var rows = new AliasCandidate[nodes.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new AliasCandidate(nodes[i], Editor.GetShownValue);
        }

        return rows;
    }

    // A value that fits the new type keeps its text and only the type changes; one that does not is converted (16 to 16px,
    // 4px to 4, 120 to 120ms) in the same edit, or, when no conversion keeps it, replaced by the type's default after the
    // user says yes. Either way it is one undo step, offered in the toast that says what happened.
    private async Task ChangeTypeAsync(TypeChoice choice)
    {
        if (Editor.Details is not { } details || Editor.SelectedNode is not { } node)
        {
            return;
        }

        var path = details.Path;
        var target = choice.Value ?? InheritedType(node);
        MessageAt(add: false);
        if (details.IsGroup || details.IsInherited || IsAliasValue || target is null || !ValueEditorFactory.IsSupported(target)
            || TypedValues.Read(target, details.ValueJson ?? details.Value ?? string.Empty) is not null)
        {
            if (!Edited(Editor.SetType(choice.Value)))
            {
                // The dropdown is mid-change; it shows the file's type again once it has settled.
                Dispatcher.UIThread.Post(LoadInspector);
            }

            return;
        }

        var before = ValueSummary.Format(details.Type, details.ValueJson ?? details.Value);
        string json;
        string message;
        if (Converted(details.TypedValue, target) is { } converted)
        {
            json = TypedValues.ToJson(converted);
            message = "Changed " + path + " to " + target + ": " + before + " became " + ValueSummary.Format(target, json);
        }
        else
        {
            json = TypedValues.DefaultJson(target)!;
            var words = ValueSummary.Format(target, json);
            var replace = await AskAsync(
                "Replace value with the default for " + target + "?",
                "The value of " + path + ", " + before + ", cannot be turned into a " + target + ". Replace it with the default " + target + " value, " + words + "? Undo puts it back.",
                "Replace value",
                "Keep it as it is").ConfigureAwait(true);
            if (!replace || Editor.Details?.Path != path)
            {
                LoadInspector();
                return;
            }

            message = "Changed " + path + " to " + target + " with the default value " + words;
        }

        if (Edited(Editor.SetTypeAndValue(choice.Value, json)))
        {
            OfferUndo(message);
        }
        else
        {
            LoadInspector();
        }
    }

    // A number, or the number of a dimension, duration or font weight, as a value of the target type; null otherwise.
    private static object? Converted(object? value, string target)
    {
        double? number = value switch
        {
            double d => d,
            TokenDimension d => d.Value,
            TokenDuration d => d.Value,
            TokenFontWeight w => w.Value,
            _ => null,
        };

        return (number, target) switch
        {
            ({ } n, "number") => n,
            ({ } n, "dimension") => new TokenDimension(n, TokenDimensionUnit.Px),
            ({ } n, "duration") => new TokenDuration(n, TokenDurationUnit.Milliseconds),
            ({ } n, "fontWeight") when n is >= 1 and <= 1000 => new TokenFontWeight(n),
            _ => null,
        };
    }

    private bool SetDeprecated(bool deprecated, string? reason)
    {
        MessageAt(add: false);
        return Edited(Editor.SetDeprecated(deprecated, reason));
    }

    // Starts every field from the selection's current state; nothing is written while it does.
    private void LoadInspector()
    {
        loadingInspector = true;
        try
        {
            var details = Editor.Details;

            // Text typed into a box and not yet written stays while the same token is shown (a value edited meanwhile, by
            // a drag that takes no keyboard, reloads the rest); a new selection, or a box left unchanged, takes the file's.
            var same = details is not null && details.Path == loadedPath;
            if (!same || descriptionText == loadedDescription)
            {
                DescriptionText = details?.Description ?? string.Empty;
            }

            if (!same || deprecationReasonText == loadedReason)
            {
                DeprecationReasonText = details?.DeprecationReason ?? string.Empty;
            }

            loadedDescription = details?.Description ?? string.Empty;
            loadedReason = details?.DeprecationReason ?? string.Empty;
            loadedPath = details?.Path;
            isDeprecatedChecked = details?.IsDeprecated ?? false;
            var choices = details is null ? [] : TypeChoicesFor(details, Editor.SelectedNode);
            if (!SameChoices(choices, typeChoices))
            {
                // Raised while the old choice is still selected: the dropdown clears its selection as its items change and
                // its binding reads the choice back then, and a new choice read then is lost in that update and never
                // offered again, leaving the dropdown blank.
                typeChoices = choices;
                OnPropertyChanged(nameof(TypeChoices));
            }

            selectedTypeChoice = Choice(typeChoices, details?.OwnType);
            usesRows = details is null ? [] : UsesOf(details);
            usedByRows = details is null ? [] : UsedByOf(details);
            LoadLayerInfo(details);
            foreach (var name in InspectorProperties)
            {
                OnPropertyChanged(name);
            }
        }
        finally
        {
            loadingInspector = false;
        }
    }

    private static readonly string[] InspectorProperties =
    [
        nameof(IsDeprecatedChecked), nameof(TypeChoices), nameof(SelectedTypeChoice), nameof(UsesRows), nameof(UsedByRows),
        nameof(HasUses), nameof(HasUsedBy), nameof(HasReferences), nameof(IsTokenSelected), nameof(IsGroupSelected),
        nameof(InspectorKind), nameof(IsAliasValue), nameof(AliasTargetText), nameof(ResolvedValueText), nameof(ValueSummaryText),
        nameof(CanMakeAlias), nameof(CanEditSelection), nameof(GroupTokenCountText), nameof(CanGoToAliasTarget), nameof(CanDetach),
        nameof(HasLayerInfo), nameof(DefiningLayerText), nameof(OverriddenRows), nameof(HasOverridden),
    ];

    // The type a token or group takes from the groups above it, which the inherit choice names.
    internal static string? InheritedType(TokenNodeViewModel? node)
    {
        for (var group = node?.Parent; group is not null; group = group.Parent)
        {
            if (group.Type is { } type)
            {
                return type;
            }
        }

        return null;
    }

    internal static TypeChoice InheritChoice(string? inherited, bool forGroup) =>
        new(null, inherited is not null ? "Inherit (" + inherited + ")" : forGroup ? "No type" : "No type of its own", inherited);

    private static List<TypeChoice> TypeChoicesFor(TokenDetails details, TokenNodeViewModel? node)
    {
        var inherited = InheritedType(node) ?? (details is { IsGroup: false, OwnType: null } ? details.Type : null);
        var choices = new List<TypeChoice> { InheritChoice(inherited, details.IsGroup) };
        foreach (var type in ValueEditorFactory.SupportedTypes)
        {
            choices.Add(new TypeChoice(type, type));
        }

        if (details.OwnType is { } own && !ValueEditorFactory.IsSupported(own))
        {
            choices.Add(new TypeChoice(own, own + " (not an official type)"));
        }

        return choices;
    }

    private static bool SameChoices(IReadOnlyList<TypeChoice> a, IReadOnlyList<TypeChoice> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private static TypeChoice? Choice(IReadOnlyList<TypeChoice> choices, string? value)
    {
        foreach (var choice in choices)
        {
            if (choice.Value == value)
            {
                return choice;
            }
        }

        return choices.Count > 0 ? choices[0] : null;
    }

    private List<ReferenceRow> UsesOf(TokenDetails details)
    {
        var rows = new List<ReferenceRow>();
        foreach (var step in details.Uses)
        {
            var path = step.Path;
            rows.Add(new ReferenceRow(path, ValueSummary.Format(details.Type, step.Alias ?? step.Value), step.Exists, () => Editor.Reveal(path)));
        }

        return rows;
    }

    private List<ReferenceRow> UsedByOf(TokenDetails details)
    {
        var rows = new List<ReferenceRow>();
        foreach (var path in details.UsedBy)
        {
            var target = path;
            rows.Add(new ReferenceRow(target, null, exists: true, () => Editor.Reveal(target)));
        }

        return rows;
    }
}

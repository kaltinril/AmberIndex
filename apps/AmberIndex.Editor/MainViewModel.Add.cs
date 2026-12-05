namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.ValueEditors;

/// <content>
/// The add dialog: a token's name, a type from the official list (or the group's, inherited), its value through the
/// type's form editor starting from a default, or an alias picked from the tokens of that type, and a description; or a
/// group's name. The library's refusal is shown in the dialog, which stays open.
/// </content>
public sealed partial class MainViewModel
{
    private const string DefaultAddType = "number";

    private bool isAddOpen;
    private bool addIsGroup;
    private bool addValueIsAlias;
    private string? addAliasTarget;
    private object? addTypedValue;
    private IReadOnlyList<TypeChoice> addTypeChoices = [];
    private TypeChoice? selectedAddTypeChoice;
    private string lastAddType = DefaultAddType;

    /// <summary>Raised when the dialog needs a new form editor: the effective type or its starting value changed.</summary>
    public event EventHandler? AddEditorChanged;

    /// <summary>Gets whether the add dialog is open.</summary>
    public bool IsAddOpen
    {
        get => isAddOpen;
        private set => Set(ref isAddOpen, value, nameof(IsAddOpen));
    }

    /// <summary>Gets whether the dialog adds a group rather than a token.</summary>
    public bool AddIsGroup
    {
        get => addIsGroup;
        private set
        {
            Set(ref addIsGroup, value, nameof(AddIsGroup));
            OnPropertyChanged(nameof(AddIsToken));
            OnPropertyChanged(nameof(AddDialogTitle));
        }
    }

    /// <summary>Gets whether the dialog adds a token.</summary>
    public bool AddIsToken => !addIsGroup;

    /// <summary>Gets the dialog's title.</summary>
    public string AddDialogTitle => addIsGroup ? "Add group" : "Add token";

    /// <summary>Gets the type dropdown's choices: inherit (when the group gives a type) and the official types.</summary>
    public IReadOnlyList<TypeChoice> AddTypeChoices => addTypeChoices;

    /// <summary>Gets or sets the type dropdown's choice, which sets <see cref="AddType"/>.</summary>
    public TypeChoice? SelectedAddTypeChoice
    {
        get => selectedAddTypeChoice;
        set
        {
            if (value is null || value == selectedAddTypeChoice)
            {
                return;
            }

            selectedAddTypeChoice = value;
            OnPropertyChanged(nameof(SelectedAddTypeChoice));
            AddType = value.Value ?? string.Empty;
        }
    }

    /// <summary>Gets the type the new token will have: the one chosen, else the group's.</summary>
    public string? AddEffectiveType => AddType.Length > 0 ? AddType : MainViewModel.InheritedTypeOfGroup(AddParentNode);

    /// <summary>Gets whether the value is typed into a form editor (the effective type has one, and no alias is chosen).</summary>
    public bool AddShowsTypedValue => AddIsToken && !addValueIsAlias && addTypedValue is not null;

    /// <summary>Gets whether the value is typed as raw JSON (the effective type has no form editor).</summary>
    public bool AddShowsRawValue => AddIsToken && !addValueIsAlias && addTypedValue is null;

    /// <summary>Gets or sets whether the new token's value is an alias picked from the list.</summary>
    public bool AddValueIsAlias
    {
        get => addValueIsAlias;
        set
        {
            Set(ref addValueIsAlias, value, nameof(AddValueIsAlias));
            OnPropertyChanged(nameof(AddValueIsLiteral));
            OnPropertyChanged(nameof(AddShowsTypedValue));
            OnPropertyChanged(nameof(AddShowsRawValue));
        }
    }

    /// <summary>Gets or sets whether the new token's value is a value of its own (the opposite of <see cref="AddValueIsAlias"/>).</summary>
    public bool AddValueIsLiteral
    {
        get => !addValueIsAlias;
        set => AddValueIsAlias = !value;
    }

    /// <summary>Gets or sets the token the new token's alias names.</summary>
    public string? AddAliasTarget
    {
        get => addAliasTarget;
        set
        {
            Set(ref addAliasTarget, value, nameof(AddAliasTarget));
            OnPropertyChanged(nameof(AddAliasText));
        }
    }

    /// <summary>Gets the chosen alias as it will be written, or a hint.</summary>
    public string AddAliasText => addAliasTarget is null ? "Pick a token below" : "{" + addAliasTarget + "}";

    /// <summary>Gets or sets the typed value the dialog's form editor shows and commits.</summary>
    public object? AddTypedValue
    {
        get => addTypedValue;
        set
        {
            Set(ref addTypedValue, value, nameof(AddTypedValue));
            OnPropertyChanged(nameof(AddShowsTypedValue));
            OnPropertyChanged(nameof(AddShowsRawValue));
        }
    }

    private TokenNodeViewModel? AddParentNode => Editor.AddParent is { Length: > 0 } parent
        ? Editor.SelectedNode is { IsGroup: true } group ? group : Editor.SelectedNode?.Parent
        : null;

    /// <summary>
    /// Opens the add dialog for a token or a group in a group: <paramref name="parentPath"/> selects it first (the empty
    /// string for the top level); <see langword="null"/> adds where <see cref="EditorViewModel.AddParent"/> says.
    /// </summary>
    /// <param name="group">Whether to add a group.</param>
    /// <param name="parentPath">The group to add into, or <see langword="null"/> for the selection's.</param>
    public void OpenAdd(bool group, string? parentPath)
    {
        if (Editor.Document is null)
        {
            return;
        }

        if (parentPath is { Length: 0 })
        {
            Editor.SelectedNode = null;
        }
        else if (parentPath is not null)
        {
            Editor.Select(parentPath);
        }

        AddIsGroup = group;
        AddName = string.Empty;
        AddDescription = string.Empty;
        AddValue = string.Empty;
        AddAliasTarget = null;
        AddValueIsAlias = false;
        MessageAt(add: true);
        SetEditMessageCleared();

        var inherited = InheritedTypeOfGroup(AddParentNode);
        var choices = new List<TypeChoice> { InheritChoice(inherited, forGroup: false) };
        foreach (var type in ValueEditorFactory.SupportedTypes)
        {
            choices.Add(new TypeChoice(type, type));
        }

        addTypeChoices = choices;
        OnPropertyChanged(nameof(AddTypeChoices));
        var start = inherited is not null ? null : lastAddType;
        selectedAddTypeChoice = choices.Find(c => c.Value == start) ?? choices[0];
        OnPropertyChanged(nameof(SelectedAddTypeChoice));
        addType = selectedAddTypeChoice.Value ?? string.Empty;
        OnPropertyChanged(nameof(AddType));
        OnAddTypeChanged();
        OnPropertyChanged(nameof(AddTarget));
        IsAddOpen = true;
    }

    /// <summary>Closes the add dialog without adding.</summary>
    public void CloseAdd() => IsAddOpen = false;

    /// <summary>Returns the tokens the new token's alias may name: those of its type, best match first.</summary>
    /// <param name="query">The search text.</param>
    public IReadOnlyList<AliasCandidate> GetAddAliasCandidates(string? query)
    {
        var type = AddEffectiveType;
        var text = query?.Trim() ?? string.Empty;
        var found = new List<(TokenNodeViewModel Node, int Score)>();
        var pending = new Stack<TokenNodeViewModel>();
        for (var i = Editor.Roots.Count - 1; i >= 0; i--)
        {
            pending.Push(Editor.Roots[i]);
        }

        var order = 0;
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(node.Children[i]);
            }

            if (node.IsGroup || node.IsInError || node.Type is null || (type is not null && node.Type != type))
            {
                continue;
            }

            var score = text.Length == 0 ? 0 : FuzzyMatcher.Score(text, node.Path);
            if (score is { } value)
            {
                found.Add((node, (value * 10000) - order++));
            }
        }

        found.Sort((a, b) => b.Score.CompareTo(a.Score));
        return found.ConvertAll(match => new AliasCandidate(match.Node, Editor.GetShownValue));
    }

    // The type a token added into the group would inherit: the group's own, else one above it.
    private static string? InheritedTypeOfGroup(TokenNodeViewModel? group) => group is null ? null : group.Type ?? InheritedType(group);

    // A new type gives the form editor its default value; text typed as raw JSON for the old type no longer applies.
    private void OnAddTypeChanged()
    {
        if (addType.Length > 0)
        {
            lastAddType = addType;
        }

        var effective = AddEffectiveType;
        AddTypedValue = TypedValues.DefaultJson(effective) is { } json ? TypedValues.Read(effective, json) : null;
        AddValue = string.Empty;
        OnPropertyChanged(nameof(AddEffectiveType));
        if (selectedAddTypeChoice?.Value != NullIfEmpty(addType))
        {
            selectedAddTypeChoice = addTypeChoices.Count == 0 ? null : (addTypeChoices as List<TypeChoice>)?.Find(c => c.Value == NullIfEmpty(addType));
            OnPropertyChanged(nameof(SelectedAddTypeChoice));
        }

        AddEditorChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    private void SetEditMessageCleared()
    {
        OnPropertyChanged(nameof(AddSectionMessage));
        OnPropertyChanged(nameof(EditSectionMessage));
    }

    // The value written: the alias, else the form editor's value, else raw JSON typed for a type with no form editor.
    private string AddValueJson()
    {
        if (addValueIsAlias)
        {
            return addAliasTarget is null ? string.Empty : "{" + addAliasTarget + "}";
        }

        // Raw JSON counts only while its box is shown: a type with a form editor writes the form's value.
        return addTypedValue is { } typed ? TypedValues.ToJson(typed) : AddValue;
    }

    private void AddToken()
    {
        if (addValueIsAlias && addAliasTarget is null)
        {
            MessageAt(add: true);
            Toasts.Show(ToastKind.Warning, "Pick the token the alias names.");
            return;
        }

        MessageAt(add: true);
        if (Edited(Editor.AddToken(AddName, AddType, AddValueJson(), AddDescription)))
        {
            AddName = string.Empty;
            AddValue = string.Empty;
            AddDescription = string.Empty;
            CloseAdd();
        }
    }

    private void AddGroup()
    {
        MessageAt(add: true);
        if (Edited(Editor.AddGroup(AddName)))
        {
            AddName = string.Empty;
            CloseAdd();
        }
    }

    /// <summary>Adds what the dialog describes: a group or a token.</summary>
    internal void ConfirmAdd()
    {
        if (addIsGroup)
        {
            AddGroup();
        }
        else
        {
            AddToken();
        }
    }
}

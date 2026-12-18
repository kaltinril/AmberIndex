namespace AmberIndex.Editor;

using System;
using System.ComponentModel;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

/// <summary>
/// The inspector card over a <see cref="MainViewModel"/>: it shows the selected token's form editor
/// (<see cref="ValueEditorFactory"/>) and commits each value to the token the editor was made for, commits the name,
/// description and deprecation reason when their boxes lose the keyboard, and opens the alias picker.
/// </summary>
public sealed partial class InspectorView : UserControl
{
    private MainViewModel? viewModel;
    private ValueEditor? editor;
    private string? editorPath;
    private string? editorType;

    // The selection a box started editing for; a box commits only to it, never to a selection made since.
    private string? focusPath;

    /// <summary>Creates the inspector; its DataContext is the view's <see cref="MainViewModel"/>.</summary>
    public InspectorView()
    {
        InitializeComponent();
        // Read after the commits already waiting (a rename the previous box made as it lost the keyboard), so the path is
        // the item's name once they apply.
        foreach (var box in new[] { RenameBox, DescriptionBox, DeprecationReasonBox })
        {
            box.GotFocus += (_, _) =>
            {
                focusPath = viewModel?.Editor.SelectedNode?.Path;
                Dispatcher.UIThread.Post(() => focusPath = viewModel?.Editor.SelectedNode?.Path);
            };
        }

        RenameBox.AddHandler(KeyDownEvent, OnRenameKeyDown, RoutingStrategies.Tunnel);
        RenameBox.LostFocus += (_, _) => CommitLater(vm => vm.RenameText, (vm, path, text) => RenameLater(vm, path, text));
        DescriptionBox.AddHandler(KeyDownEvent, OnDescriptionKeyDown, RoutingStrategies.Tunnel);
        DescriptionBox.LostFocus += (_, _) => CommitLater(vm => vm.DescriptionText, (vm, path, text) => vm.CommitDescriptionAt(path, text));
        DeprecationReasonBox.AddHandler(KeyDownEvent, OnReasonKeyDown, RoutingStrategies.Tunnel);
        DeprecationReasonBox.LostFocus += (_, _) => CommitLater(vm => vm.DeprecationReasonText, (vm, path, text) => vm.CommitDeprecationReasonAt(path, text));
        InspectorAliasPicker.Picked += (_, path) => viewModel?.SetAlias(path);
    }

    /// <summary>Gets the form editor shown for the selected token, or <see langword="null"/>.</summary>
    internal ValueEditor? ValueEditor => editor;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (viewModel is not null)
        {
            viewModel.Editor.PropertyChanged -= OnEditorChanged;
            viewModel.Renamed -= OnRenamed;
        }

        viewModel = DataContext as MainViewModel;
        if (viewModel is not null)
        {
            viewModel.Editor.PropertyChanged += OnEditorChanged;
            viewModel.Renamed += OnRenamed;
        }

        ShowValueEditor();
    }

    // A box editing the renamed item, or something inside it, follows it to its new path.
    private void OnRenamed(object? sender, RenamedEventArgs e)
    {
        if (focusPath == e.OldPath)
        {
            focusPath = e.NewPath;
        }
        else if (focusPath is { } path && path.StartsWith(e.OldPath + ".", StringComparison.Ordinal))
        {
            focusPath = e.NewPath + path[e.OldPath.Length..];
        }
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorViewModel.Details))
        {
            if (editorPath != viewModel?.Editor.Details?.Path)
            {
                InspectorAliasPicker.IsVisible = false;
            }

            ShowValueEditor();
        }
    }

    // A new selection gets a new editor; a new state of the same token (after an edit or an undo) is shown in the editor
    // already there, so the keyboard and a half-typed field stay where they are.
    private void ShowValueEditor()
    {
        var details = viewModel?.Editor.Details;
        var editable = details is { IsGroup: false, IsInherited: false, Uses.Count: 0 };
        if (!editable)
        {
            SetEditor(null, null, null);
            ShowSummary(details, show: details is { IsGroup: false, IsInherited: false, Uses.Count: 0 });
            return;
        }

        if (editor is not null && editorPath == details!.Path && editorType == details.Type && details.TypedValue is { } typed
            && (details.ValueJson is null || ValueEditorFactory.IsPlainValue(details.ValueJson)))
        {
            try
            {
                if (editor is ColorEditor color)
                {
                    color.WrittenAsHex = ValueEditorFactory.IsHexString(details.ValueJson);
                }

                editor.Value = typed;
                ShowSummary(details, show: false);
                return;
            }
            catch (ArgumentException)
            {
                // A value the editor cannot show (a font weight out of its range): a new editor decides.
            }
        }

        var created = ValueEditorFactory.Create(details!.Type, details.TypedValue, details.ValueJson);
        SetEditor(created, details.Path, details.Type);
        ShowSummary(details, show: created is null);
    }

    private void SetEditor(ValueEditor? next, string? path, string? type)
    {
        editor = next;
        editorPath = path;
        editorType = type;
        if (next is not null && path is not null)
        {
            // The path is captured: the commit can come after another row was clicked, and belongs to this token.
            next.ValueCommitted += (_, e) => Commit(next, path, e.Value);
        }

        ValueEditorHost.Content = next;
    }

    // Applied after the event that caused it has finished: a commit on focus loss comes in the middle of a click on
    // another row, and writing then would replace the tree's rows before the list selects the one clicked.
    private void Commit(ValueEditor source, string path, object value) => Dispatcher.UIThread.Post(() => CommitNow(source, path, value));

    private void CommitNow(ValueEditor source, string path, object value)
    {
        if (viewModel is not { } vm || vm.CommitTypedValue(path, value) || !ReferenceEquals(source, editor))
        {
            return;
        }

        // Refused: the editor shows the file's value again.
        if (vm.Editor.Details is { TypedValue: { } current } details && details.Path == path)
        {
            try
            {
                source.Value = current;
            }
            catch (ArgumentException)
            {
            }
        }
    }

    private void ShowSummary(TokenDetails? details, bool show)
    {
        ValueSummaryPanel.IsVisible = show;
        if (!show || details is null)
        {
            return;
        }

        ValueSummaryHint.Text = details.Type is null
            ? "This token has no type, so it has no form; edit its JSON under Advanced, or set a type above."
            : ValueEditorFactory.IsSupported(details.Type)
                ? "This value refers to other tokens inside it; edit its JSON under Advanced so they stay references."
                : "'" + details.Type + "' is not an official DTCG type, so it has no form; edit its JSON under Advanced.";
    }

    // A box commits what was typed into it, for the token it was typed for, once the click that took the keyboard away
    // has selected its row (see Commit).
    private void CommitLater(Func<MainViewModel, string> text, Func<MainViewModel, string, string, bool> commit)
    {
        if (viewModel is not { } vm || focusPath is not { } path)
        {
            return;
        }

        var typed = text(vm);
        Dispatcher.UIThread.Post(() => commit(vm, path, typed));
    }

    // The rename may wait for the prompt's answer; the box has nothing more to do with it.
    private static bool RenameLater(MainViewModel vm, string path, string text)
    {
        _ = vm.RenameAtAsync(path, text);
        return true;
    }

    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (viewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (vm.Editor.SelectedNode?.Path is { } path)
            {
                _ = vm.RenameAtAsync(path, vm.RenameText);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.RevertName();
            e.Handled = true;
        }
    }

    private void OnDescriptionKeyDown(object? sender, KeyEventArgs e)
    {
        if (viewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            vm.RevertDescription();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            vm.CommitDescription();
            e.Handled = true;
        }
    }

    private void OnReasonKeyDown(object? sender, KeyEventArgs e)
    {
        if (viewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            vm.CommitDeprecationReason();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.RevertDeprecationReason();
            e.Handled = true;
        }
    }

    private void OnChangeAliasClicked(object? sender, RoutedEventArgs e) => OpenAliasPicker();

    private void OnMakeAliasClicked(object? sender, RoutedEventArgs e) => OpenAliasPicker();

    private void OpenAliasPicker()
    {
        if (viewModel is { } vm)
        {
            InspectorAliasPicker.Open(vm.GetAliasCandidates);
        }
    }

    private void OnGoToTargetClicked(object? sender, RoutedEventArgs e) => viewModel?.GoToAliasTarget();

    private void OnDetachClicked(object? sender, RoutedEventArgs e) => viewModel?.DetachAlias();

    private void OnCopyPathClicked(object? sender, RoutedEventArgs e)
    {
        if (viewModel is { Editor.Details.Path: { } path } vm)
        {
            _ = vm.CopyAsync(path, "path " + path);
        }
    }

    private void OnAddTokenHereClicked(object? sender, RoutedEventArgs e)
    {
        if (viewModel is { Editor.SelectedNode: { IsGroup: true } group } vm)
        {
            vm.OpenAdd(group: false, group.Path);
        }
    }

    private void OnAddGroupHereClicked(object? sender, RoutedEventArgs e)
    {
        if (viewModel is { Editor.SelectedNode: { IsGroup: true } group } vm)
        {
            vm.OpenAdd(group: true, group.Path);
        }
    }
}

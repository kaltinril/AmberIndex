namespace AmberIndex.Editor;

using System;
using System.ComponentModel;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>
/// The add dialog's card over a <see cref="MainViewModel"/>: it shows the chosen type's form editor with its default value
/// (kept in <see cref="MainViewModel.AddTypedValue"/> as the user edits it) and the alias picker, and adds on Enter.
/// </summary>
public sealed partial class AddTokenDialog : UserControl
{
    private MainViewModel? viewModel;

    /// <summary>Creates the card; its DataContext is the view's <see cref="MainViewModel"/>.</summary>
    public AddTokenDialog()
    {
        InitializeComponent();
        AddAliasPicker.ClosesOnPick = false;
        AddAliasPicker.Picked += (_, path) =>
        {
            if (viewModel is { } vm)
            {
                vm.AddAliasTarget = path;
            }
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (viewModel is not null)
        {
            viewModel.AddEditorChanged -= OnAddEditorChanged;
            viewModel.PropertyChanged -= OnViewModelChanged;
        }

        viewModel = DataContext as MainViewModel;
        if (viewModel is not null)
        {
            viewModel.AddEditorChanged += OnAddEditorChanged;
            viewModel.PropertyChanged += OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (viewModel is not { } vm)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsAddOpen) when vm.IsAddOpen:
                Dispatcher.UIThread.Post(() => AddNameBox.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
                AddNameBox.Focus(NavigationMethod.Tab);
                break;
            case nameof(MainViewModel.AddValueIsAlias) when vm.AddValueIsAlias:
                AddAliasPicker.Open(vm.GetAddAliasCandidates);
                break;
        }
    }

    // A new type (or a new dialog) gets the type's form editor, starting from its default value.
    private void OnAddEditorChanged(object? sender, EventArgs e)
    {
        if (viewModel is not { } vm)
        {
            return;
        }

        var editor = ValueEditorFactory.Create(vm.AddEffectiveType, vm.AddTypedValue, null);
        if (editor is not null)
        {
            editor.FormMaxWidth = double.PositiveInfinity;
            editor.ValueCommitted += (_, args) =>
            {
                if (ReferenceEquals(AddValueHost.Content, editor))
                {
                    vm.AddTypedValue = args.Value;
                }
            };
        }

        AddValueHost.Content = editor;
        if (vm.AddValueIsAlias)
        {
            AddAliasPicker.Refresh(vm.GetAddAliasCandidates);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (viewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            // An open list or an alias search with text takes Escape first.
            if (AddTypeBox.IsDropDownOpen || !string.IsNullOrEmpty(AddAliasPicker.SearchBox.Text) && AddAliasPicker.IsKeyboardFocusWithin)
            {
                return;
            }

            vm.CloseAdd();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is Control source
            && (source.FindAncestorOfType<TextBox>(includeSelf: true) is { Name: "AddNameBox" or "AddDescriptionBox" or "AddValueBox" }
                || source is RadioButton or ComboBox))
        {
            vm.ConfirmAdd();
            e.Handled = true;
        }
    }

    private void OnConfirmClicked(object? sender, RoutedEventArgs e) => viewModel?.ConfirmAdd();

    private void OnCancelClicked(object? sender, RoutedEventArgs e) => viewModel?.CloseAdd();
}

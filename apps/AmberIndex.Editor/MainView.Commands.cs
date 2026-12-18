namespace AmberIndex.Editor;

using System;
using System.Collections.Generic;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

/// <content>
/// The editor's commands: every <see cref="StandardCommand"/> and the editor's own, in one registry that the shortcuts,
/// the command palette, the tree's context menu and the buttons share; Go to token and Move to use the palette.
/// </content>
public sealed partial class MainView
{
    private const string CopyAliasId = "edit.copyAlias";
    private const string CopyValueId = "edit.copyValue";
    private const string AddTokenId = "edit.addToken";
    private const string AddGroupId = "edit.addGroup";
    private const string MoveToId = "edit.moveTo";
    private const string AddLayerId = "file.addLayer";
    private const string RemoveLayerId = "file.removeLayer";
    private const string MoveLayerUpId = "file.moveLayerUp";
    private const string MoveLayerDownId = "file.moveLayerDown";

    private bool HasFile => viewModel?.HasFile == true && !IsModal;

    private bool HasSelection => viewModel?.Editor.SelectedNode is not null && !IsModal;

    private bool HasWrittenSelection => viewModel?.Editor.SelectedNode is { IsInherited: false } && !IsModal;

    private bool HasToken => viewModel?.Editor.Details is { IsGroup: false } && !IsModal;

    private bool Free => !IsModal;

    private CommandRegistry BuildCommands(EditorShell editorShell)
    {
        var registry = editorShell.CreateRegistry();
        registry.Add(StandardCommand.New, () => viewModel?.NewCommand.Execute(null), () => Free);
        registry.Add(StandardCommand.Open, () => viewModel?.OpenCommand.Execute(null), () => Free);
        registry.Add(StandardCommand.Save, () => viewModel?.SaveCommand.Execute(null), () => Free && viewModel?.SaveCommand.CanExecute(null) == true);
        registry.Add(StandardCommand.SaveAs, () => viewModel?.SaveAsCommand.Execute(null), () => Free && viewModel?.SaveAsCommand.CanExecute(null) == true);
        registry.Add(StandardCommand.Close, () => viewModel?.CloseCommand.Execute(null), () => HasFile);
        registry.Add(AddLayerId, "Add layer...", "File", () => viewModel?.AddLayerCommand.Execute(null), () => HasFile, "Icon.Layers");
        registry.Add(RemoveLayerId, "Remove the active layer", "File", () => viewModel?.RemoveLayerCommand.Execute(null), () => Free && viewModel?.RemoveLayerCommand.CanExecute(null) == true, "Icon.Close");
        registry.Add(MoveLayerUpId, "Move the active layer up", "File", () => viewModel?.MoveLayerUpCommand.Execute(null), () => Free && viewModel?.MoveLayerUpCommand.CanExecute(null) == true, "Icon.Up");
        registry.Add(MoveLayerDownId, "Move the active layer down", "File", () => viewModel?.MoveLayerDownCommand.Execute(null), () => Free && viewModel?.MoveLayerDownCommand.CanExecute(null) == true, "Icon.Down");
        registry.Add(StandardCommand.Undo, () => viewModel?.Undo(), () => Free && viewModel?.Editor.CanUndo == true);
        registry.Add(StandardCommand.Redo, () => viewModel?.Redo(), () => Free && viewModel?.Editor.CanRedo == true);
        registry.Add(StandardCommand.Find, FocusSearch, () => HasFile);
        registry.Add(StandardCommand.Rename, BeginRename, () => HasWrittenSelection);
        registry.Add(StandardCommand.Delete, () => viewModel?.DeleteSelected(), () => HasWrittenSelection);
        registry.Add(StandardCommand.Duplicate, () => viewModel?.DuplicateSelected(), () => HasWrittenSelection);
        registry.Add(StandardCommand.CopyPath, CopyPath, () => HasSelection);
        registry.Add(CopyAliasId, "Copy as alias", "Edit", CopyAlias, () => HasToken, "Icon.Alias");
        registry.Add(CopyValueId, "Copy value", "Edit", CopyValue, () => HasToken, "Icon.Copy");
        registry.Add(AddTokenId, "Add token here", "Edit", () => viewModel?.OpenAdd(group: false, parentPath: null), () => HasFile, "Icon.Plus");
        registry.Add(AddGroupId, "Add group here", "Edit", () => viewModel?.OpenAdd(group: true, parentPath: null), () => HasFile, "Icon.Folder");
        registry.Add(MoveToId, "Move to...", "Edit", ShowMoveTo, () => HasWrittenSelection, "Icon.Move");
        registry.Add(StandardCommand.CommandPalette, ShowPalette, () => viewModel is not { IsPromptOpen: true });
        registry.Add(StandardCommand.GoToToken, ShowGoToToken, () => HasFile);
        registry.Add(StandardCommand.ExpandAll, () => viewModel?.Editor.ExpandAll(), () => HasFile);
        registry.Add(StandardCommand.CollapseAll, () => viewModel?.Editor.CollapseAll(), () => HasFile);
        registry.Add(StandardCommand.ToggleTheme, ToggleTheme);
        registry.Add(StandardCommand.ToggleProblems, ToggleProblems, () => HasFile);
        registry.Add(StandardCommand.Dismiss, Dismiss, CanDismiss);
        TokenTree.ContextMenu = BuildContextMenu(registry);
        return registry;
    }

    // The row commands with their shortcuts and icons, in the order a file browser's menu has them.
    private ContextMenu BuildContextMenu(CommandRegistry registry)
    {
        var menu = new ContextMenu();
        string[][] groups =
        [
            [StandardCommand.Rename.Id, StandardCommand.Duplicate.Id, StandardCommand.Delete.Id],
            [StandardCommand.CopyPath.Id, CopyAliasId, CopyValueId],
            [AddTokenId, AddGroupId, MoveToId],
            [StandardCommand.ExpandAll.Id, StandardCommand.CollapseAll.Id],
        ];
        foreach (var group in groups)
        {
            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

            foreach (var id in group)
            {
                var command = registry.Find(id)!;
                var item = new MenuItem
                {
                    Header = command.Title,
                    Command = command,
                    InputGesture = command.Gestures.Count > 0 ? command.Gestures[0] : null,
                };
                if (command.IconKey is { } key && this.FindResource(key) is Geometry icon)
                {
                    item.Icon = new Icon { Data = icon, Width = 14, Height = 14 };
                }

                AutomationPropertiesName(item, command.Title);
                menu.Items.Add(item);
            }
        }

        // What can run changes with the row right-clicked, which the list selects before the menu opens.
        menu.Opening += (_, _) => registry.RefreshCanExecute();
        return menu;
    }

    private static void AutomationPropertiesName(MenuItem item, string name) => Avalonia.Automation.AutomationProperties.SetName(item, name);

    private void ShowPalette()
    {
        if (Commands is { } registry && viewModel is { IsPromptOpen: false })
        {
            viewModel.CloseAdd();
            Palette.ShowCommands(registry);
        }
    }

    private void ShowGoToToken()
    {
        if (viewModel is not { HasFile: true } vm)
        {
            return;
        }

        var items = new List<PaletteItem>();
        foreach (var node in AllNodes(vm.Editor))
        {
            if (!node.IsGroup)
            {
                items.Add(new PaletteItem(node.Path, node.Type ?? "no type")
                {
                    IconKey = node.Type is null ? "Icon.Token" : "Type." + node.Type,
                    IsCode = true,
                    Tag = node.Path,
                });
            }
        }

        Palette.ShowItems(items, "Go to a token by its path", item =>
        {
            if (item.Tag is string path && vm.Editor.Reveal(path))
            {
                FocusSelectedRow();
            }
        }, "No token matches");
    }

    private void ShowMoveTo()
    {
        if (viewModel is not { Editor.SelectedNode: { } node } vm)
        {
            return;
        }

        var items = new List<PaletteItem>();
        foreach (var target in vm.Editor.GetMoveTargets())
        {
            items.Add(new PaletteItem(target.Length == 0 ? "(top level)" : target, target.Length == 0 ? "the file's root" : "group")
            {
                IconKey = "Icon.Folder",
                IsCode = target.Length > 0,
                Tag = target,
            });
        }

        Palette.ShowItems(items, "Move " + node.Name + " into a group", item =>
        {
            if (item.Tag is string target)
            {
                _ = MoveSelectedAsync(vm, target);
            }
        }, "No group to move it into");
    }

    private void ToggleProblems()
    {
        if (viewModel is { } vm)
        {
            vm.ProblemsExpanded = !vm.ProblemsExpanded;
        }
    }

    private void FocusSearch()
    {
        SearchBox.Focus(NavigationMethod.Tab);
        SearchBox.SelectAll();
    }

    private void CopyPath()
    {
        if (viewModel is { Editor.SelectedNode.Path: { } path } vm)
        {
            _ = vm.CopyAsync(path, "path " + path);
        }
    }

    private void CopyAlias()
    {
        if (viewModel is { Editor.Details.AliasReference: { } alias } vm)
        {
            _ = vm.CopyAsync(alias, alias);
        }
    }

    private void CopyValue()
    {
        if (viewModel is { Editor.Details: { IsGroup: false } details } vm && (details.ValueJson ?? details.Value) is { } value)
        {
            _ = vm.CopyAsync(value, "the value of " + details.Path);
        }
    }

    private static IEnumerable<TokenNodeViewModel> AllNodes(EditorViewModel editor)
    {
        var pending = new Stack<TokenNodeViewModel>();
        for (var i = editor.Roots.Count - 1; i >= 0; i--)
        {
            pending.Push(editor.Roots[i]);
        }

        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(node.Children[i]);
            }
        }
    }

    private void FocusSelectedRowSoon() => Dispatcher.UIThread.Post(FocusSelectedRow, DispatcherPriority.Loaded);
}

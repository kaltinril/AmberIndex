using System.Linq;
using AmberIndex.Editor.Shell;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The standard shortcut map: Ctrl on Windows and Linux, Cmd (Meta) on macOS.</summary>
public sealed class StandardGesturesTests
{
    [Theory]
    [InlineData("file.new", Key.N, KeyModifiers.None)]
    [InlineData("file.open", Key.O, KeyModifiers.None)]
    [InlineData("file.save", Key.S, KeyModifiers.None)]
    [InlineData("file.saveAs", Key.S, KeyModifiers.Shift)]
    [InlineData("file.close", Key.W, KeyModifiers.None)]
    [InlineData("edit.undo", Key.Z, KeyModifiers.None)]
    [InlineData("edit.find", Key.F, KeyModifiers.None)]
    [InlineData("edit.duplicate", Key.D, KeyModifiers.None)]
    [InlineData("edit.copyPath", Key.C, KeyModifiers.Shift)]
    [InlineData("view.toggleProblems", Key.J, KeyModifiers.None)]
    [InlineData("go.token", Key.P, KeyModifiers.None)]
    public void Command_shortcuts_use_ctrl_on_windows_and_linux_and_cmd_on_macos(string id, Key key, KeyModifiers extra)
    {
        StandardGestures.For(id, ShortcutPlatform.Windows)[0].ShouldBe(new KeyGesture(key, KeyModifiers.Control | extra));
        StandardGestures.For(id, ShortcutPlatform.Linux)[0].ShouldBe(new KeyGesture(key, KeyModifiers.Control | extra));
        StandardGestures.For(id, ShortcutPlatform.MacOS)[0].ShouldBe(new KeyGesture(key, KeyModifiers.Meta | extra));
    }

    [Fact]
    public void Redo_has_both_conventions_with_the_platform_s_own_first()
    {
        StandardGestures.For(StandardCommand.Redo.Id, ShortcutPlatform.Windows).ShouldBe(
            [new KeyGesture(Key.Y, KeyModifiers.Control), new KeyGesture(Key.Z, KeyModifiers.Control | KeyModifiers.Shift)]);
        StandardGestures.For(StandardCommand.Redo.Id, ShortcutPlatform.MacOS).ShouldBe(
            [new KeyGesture(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift), new KeyGesture(Key.Y, KeyModifiers.Meta)]);
    }

    [Fact]
    public void The_command_palette_opens_with_ctrl_shift_p_or_ctrl_k()
    {
        StandardGestures.For(StandardCommand.CommandPalette.Id, ShortcutPlatform.Windows).ShouldBe(
            [new KeyGesture(Key.P, KeyModifiers.Control | KeyModifiers.Shift), new KeyGesture(Key.K, KeyModifiers.Control)]);
        StandardGestures.For(StandardCommand.CommandPalette.Id, ShortcutPlatform.MacOS).ShouldBe(
            [new KeyGesture(Key.P, KeyModifiers.Meta | KeyModifiers.Shift), new KeyGesture(Key.K, KeyModifiers.Meta)]);
    }

    [Fact]
    public void Rename_delete_and_dismiss_use_plain_keys_and_macos_also_deletes_with_cmd_backspace()
    {
        StandardGestures.For(StandardCommand.Rename.Id, ShortcutPlatform.Windows).ShouldBe([new KeyGesture(Key.F2)]);
        StandardGestures.For(StandardCommand.Rename.Id, ShortcutPlatform.MacOS).ShouldBe([new KeyGesture(Key.F2)]);
        StandardGestures.For(StandardCommand.Delete.Id, ShortcutPlatform.Windows).ShouldBe([new KeyGesture(Key.Delete)]);
        StandardGestures.For(StandardCommand.Delete.Id, ShortcutPlatform.MacOS).ShouldBe([new KeyGesture(Key.Delete), new KeyGesture(Key.Back, KeyModifiers.Meta)]);
        StandardGestures.For(StandardCommand.Dismiss.Id, ShortcutPlatform.Windows).ShouldBe([new KeyGesture(Key.Escape)]);
    }

    [Fact]
    public void Commands_without_a_standard_shortcut_have_none()
    {
        StandardGestures.For(StandardCommand.ExpandAll.Id, ShortcutPlatform.Windows).ShouldBeEmpty();
        StandardGestures.For(StandardCommand.CollapseAll.Id, ShortcutPlatform.Windows).ShouldBeEmpty();
        StandardGestures.For(StandardCommand.ToggleTheme.Id, ShortcutPlatform.Windows).ShouldBeEmpty();
        StandardGestures.For("my.own", ShortcutPlatform.Windows).ShouldBeEmpty();
    }

    [Fact]
    public void No_two_standard_commands_share_a_shortcut()
    {
        foreach (var platform in new[] { ShortcutPlatform.Windows, ShortcutPlatform.MacOS })
        {
            var all = StandardCommand.All.SelectMany(c => StandardGestures.For(c.Id, platform)).ToList();
            all.Distinct().Count().ShouldBe(all.Count, platform.Name);
        }
    }

    [Fact]
    public void Shortcuts_are_shown_as_text_on_windows_and_as_symbols_on_macos()
    {
        var saveAs = new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift);
        GestureText.Format(saveAs, ShortcutPlatform.Windows).ShouldBe("Ctrl+Shift+S");
        GestureText.Parts(saveAs, ShortcutPlatform.Windows).ShouldBe(["Ctrl", "Shift", "S"]);
        GestureText.Format(new KeyGesture(Key.Delete), ShortcutPlatform.Windows).ShouldBe("Del");
        GestureText.Format(new KeyGesture(Key.Escape), ShortcutPlatform.Windows).ShouldBe("Esc");

        var macSaveAs = new KeyGesture(Key.S, KeyModifiers.Meta | KeyModifiers.Shift);
        GestureText.Parts(macSaveAs, ShortcutPlatform.MacOS).ShouldBe(["⇧", "⌘", "S"]);
        GestureText.Format(macSaveAs, ShortcutPlatform.MacOS).ShouldBe("⇧⌘S");
        GestureText.Format(new KeyGesture(Key.Back, KeyModifiers.Meta), ShortcutPlatform.MacOS).ShouldBe("⌘⌫");
    }

    [Fact]
    public void A_registry_gives_each_standard_command_the_platform_s_shortcuts()
    {
        var registry = new CommandRegistry(ShortcutPlatform.MacOS);
        var saved = 0;

        var save = registry.Add(StandardCommand.Save, () => saved++);

        save.Title.ShouldBe("Save");
        save.Category.ShouldBe("File");
        save.IconKey.ShouldBe("Icon.Save");
        save.Gestures.ShouldBe([new KeyGesture(Key.S, KeyModifiers.Meta)]);
        save.GestureText.ShouldBe("⌘S");
        registry.Find("file.save").ShouldBeSameAs(save);
        registry.Find("file.open").ShouldBeNull();
        save.Execute();
        saved.ShouldBe(1);
    }

    [Fact]
    public void A_command_that_cannot_run_ignores_execute_and_reports_its_state_change()
    {
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var enabled = false;
        var runs = 0;
        var command = registry.Add("my.thing", "Do the thing", "Tools", () => runs++, () => enabled);
        var changes = 0;
        ((System.Windows.Input.ICommand)command).CanExecuteChanged += (_, _) => changes++;

        command.Execute();
        runs.ShouldBe(0);
        command.CanExecute().ShouldBeFalse();

        enabled = true;
        registry.RefreshCanExecute();
        changes.ShouldBe(1);
        command.Execute();
        runs.ShouldBe(1);
        command.Gestures.ShouldBeEmpty();
    }

    [Fact]
    public void Adding_the_same_command_id_twice_is_refused()
    {
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        registry.Add(StandardCommand.Save, () => { });

        Should.Throw<System.ArgumentException>(() => registry.Add(StandardCommand.Save, () => { }));
    }
}

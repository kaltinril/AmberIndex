using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using AmberIndex.Editor.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The registry's shortcuts run their commands, except where a focused text box owns the keys.</summary>
public sealed class ShortcutInstallerTests
{
    [Fact]
    public Task A_shortcut_runs_its_command() => Headless.Run(() =>
    {
        var (window, _, _) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var saves = 0;
        registry.Add(StandardCommand.Save, () => saves++);
        ShortcutInstaller.Install(window, registry);

        Press(window, Key.S, RawInputModifiers.Control);

        saves.ShouldBe(1);
    });

    [Fact]
    public Task A_command_that_cannot_run_ignores_its_shortcut() => Headless.Run(() =>
    {
        var (window, _, _) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var saves = 0;
        registry.Add(StandardCommand.Save, () => saves++, () => false);
        ShortcutInstaller.Install(window, registry);

        Press(window, Key.S, RawInputModifiers.Control);

        saves.ShouldBe(0);
    });

    [Fact]
    public Task Every_gesture_of_a_command_runs_it() => Headless.Run(() =>
    {
        var (window, _, _) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var opens = 0;
        registry.Add(StandardCommand.CommandPalette, () => opens++);
        ShortcutInstaller.Install(window, registry);

        Press(window, Key.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        Press(window, Key.K, RawInputModifiers.Control);

        opens.ShouldBe(2);
    });

    [Fact]
    public Task On_macos_shortcuts_use_cmd_and_not_ctrl() => Headless.Run(() =>
    {
        var (window, _, _) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.MacOS);
        var saves = 0;
        registry.Add(StandardCommand.Save, () => saves++);
        ShortcutInstaller.Install(window, registry);

        Press(window, Key.S, RawInputModifiers.Control);
        saves.ShouldBe(0);
        Press(window, Key.S, RawInputModifiers.Meta);
        saves.ShouldBe(1);
    });

    [Fact]
    public Task While_a_text_box_has_the_keyboard_its_editing_keys_stay_with_it() => Headless.Run(() =>
    {
        var (window, box, button) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var duplicates = 0;
        var deletes = 0;
        var saves = 0;
        registry.Add(StandardCommand.Duplicate, () => duplicates++);
        registry.Add(StandardCommand.Delete, () => deletes++);
        registry.Add(StandardCommand.Save, () => saves++);
        ShortcutInstaller.Install(window, registry);

        box.Focus();
        Ui.Settle();
        Press(window, Key.D, RawInputModifiers.Control);
        Press(window, Key.Delete, RawInputModifiers.None);
        Press(window, Key.S, RawInputModifiers.Control);

        duplicates.ShouldBe(0);
        deletes.ShouldBe(0);
        saves.ShouldBe(1);

        button.Focus();
        Ui.Settle();
        Press(window, Key.D, RawInputModifiers.Control);
        Press(window, Key.Delete, RawInputModifiers.None);

        duplicates.ShouldBe(1);
        deletes.ShouldBe(1);
    });

    [Fact]
    public Task Disposing_the_installation_removes_its_shortcuts() => Headless.Run(() =>
    {
        var (window, _, _) = ShowWindow();
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        var saves = 0;
        registry.Add(StandardCommand.Save, () => saves++);
        var installed = ShortcutInstaller.Install(window, registry);

        installed.Dispose();
        Press(window, Key.S, RawInputModifiers.Control);

        saves.ShouldBe(0);
        window.KeyBindings.ShouldBeEmpty();
    });

    [Fact]
    public void The_browser_keeps_its_defaults_only_for_text_editing_and_keys_it_never_gives_up()
    {
        var registry = new CommandRegistry(ShortcutPlatform.Windows);
        foreach (var command in StandardCommand.All)
        {
            registry.Add(command, () => { });
        }

        var reserved = BrowserShortcuts.Reserved(registry);

        reserved.ShouldContain("ctrl+s");
        reserved.ShouldContain("ctrl+shift+s");
        reserved.ShouldContain("ctrl+o");
        reserved.ShouldContain("ctrl+p");
        reserved.ShouldContain("ctrl+shift+p");
        reserved.ShouldContain("ctrl+k");
        reserved.ShouldContain("ctrl+f");
        reserved.ShouldContain("ctrl+j");
        reserved.ShouldContain("ctrl+d");
        reserved.ShouldNotContain("ctrl+z");
        reserved.ShouldNotContain("ctrl+y");
        reserved.ShouldNotContain("ctrl+shift+z");
        reserved.ShouldNotContain("ctrl+n");
        reserved.ShouldNotContain("ctrl+w");
        reserved.ShouldNotContain("delete");
        reserved.ShouldNotContain("escape");

        var mac = new CommandRegistry(ShortcutPlatform.MacOS);
        mac.Add(StandardCommand.Save, () => { });
        BrowserShortcuts.Reserved(mac).ShouldBe(["meta+s"]);

        BrowserShortcuts.ForStandardCommands(ShortcutPlatform.Windows).ShouldBe(reserved);
        BrowserShortcuts.ForStandardCommands(ShortcutPlatform.MacOS).ShouldContain("shift+meta+p");
    }

    private static (Window Window, TextBox Box, Button Button) ShowWindow()
    {
        var box = new TextBox { Text = "Speed" };
        var button = new Button { Content = "A button" };
        var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { box, button } } };
        window.Show();
        Ui.Settle();
        return (window, box, button);
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Ui.Settle();
    }
}

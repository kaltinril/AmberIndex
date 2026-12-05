using AmberIndex.Editor.Shell;
using Avalonia.Input;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>Which shortcuts belong to a focused text box rather than to the editor's commands.</summary>
public sealed class TextEditingGesturesTests
{
    [Theory]
    [InlineData(Key.Z, KeyModifiers.Control)]
    [InlineData(Key.Y, KeyModifiers.Control)]
    [InlineData(Key.Z, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(Key.C, KeyModifiers.Control)]
    [InlineData(Key.X, KeyModifiers.Control)]
    [InlineData(Key.V, KeyModifiers.Control)]
    [InlineData(Key.A, KeyModifiers.Control)]
    [InlineData(Key.D, KeyModifiers.Control)]
    [InlineData(Key.Delete, KeyModifiers.None)]
    [InlineData(Key.Back, KeyModifiers.None)]
    [InlineData(Key.Delete, KeyModifiers.Control)]
    [InlineData(Key.Left, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(Key.Home, KeyModifiers.None)]
    [InlineData(Key.A, KeyModifiers.None)]
    [InlineData(Key.A, KeyModifiers.Shift)]
    public void Text_editing_shortcuts_belong_to_the_text_box(Key key, KeyModifiers modifiers) =>
        TextEditingGestures.Clashes(new KeyGesture(key, modifiers), ShortcutPlatform.Windows).ShouldBeTrue();

    [Theory]
    [InlineData(Key.S, KeyModifiers.Control)]
    [InlineData(Key.S, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(Key.P, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(Key.C, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(Key.F, KeyModifiers.Control)]
    [InlineData(Key.J, KeyModifiers.Control)]
    [InlineData(Key.F2, KeyModifiers.None)]
    [InlineData(Key.Escape, KeyModifiers.None)]
    public void Editor_commands_still_run_while_typing(Key key, KeyModifiers modifiers) =>
        TextEditingGestures.Clashes(new KeyGesture(key, modifiers), ShortcutPlatform.Windows).ShouldBeFalse();

    [Fact]
    public void On_macos_the_cmd_versions_clash_and_the_ctrl_versions_do_not()
    {
        TextEditingGestures.Clashes(new KeyGesture(Key.Z, KeyModifiers.Meta), ShortcutPlatform.MacOS).ShouldBeTrue();
        TextEditingGestures.Clashes(new KeyGesture(Key.Back, KeyModifiers.Meta), ShortcutPlatform.MacOS).ShouldBeTrue();
        TextEditingGestures.Clashes(new KeyGesture(Key.S, KeyModifiers.Meta), ShortcutPlatform.MacOS).ShouldBeFalse();
    }
}

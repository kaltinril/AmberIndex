using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>number</c> editor: one number field.</summary>
public sealed class NumberEditorTests
{
    [Fact]
    public Task Typing_arithmetic_commits_one_double() => Headless.Run(() =>
    {
        var editor = new NumberEditor(12.5);
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "40/2");

        events.Commits.ShouldBe([20.0]);
        editor.Value.ShouldBe(20.0);
    });

    [Fact]
    public Task Invalid_text_shows_the_editor_message_and_commits_nothing() => Headless.Run(() =>
    {
        var editor = new NumberEditor(12.5);
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "twelve");

        events.Commits.ShouldBeEmpty();
        editor.IsValid.ShouldBeFalse();
        editor.ValidationMessage.ShouldNotBeNull().ShouldContain("Not a number", Case.Sensitive);
        var message = editor.Part<TextBlock>("ValidationText");
        message.IsEffectivelyVisible.ShouldBeTrue();
        message.Text.ShouldBe(editor.ValidationMessage);
    });
}

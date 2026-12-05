using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>duration</c> editor: a number field and an ms or s unit box.</summary>
public sealed class DurationEditorTests
{
    private static TokenDuration Ms(double value) => new(value, TokenDurationUnit.Milliseconds);

    [Fact]
    public Task Typing_switching_the_unit_and_typing_a_unit_each_commit_one_duration() => Headless.Run(() =>
    {
        var editor = new DurationEditor(Ms(200));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "350");
        editor.Part<ComboBox>("UnitBox").SelectedIndex = 1;
        Ui.Settle();
        window.Enter(editor.Part<TextBox>("NumberBox"), "250ms");

        events.Commits.ShouldBe([Ms(350), new TokenDuration(350, TokenDurationUnit.Seconds), Ms(250)]);
    });

    [Fact]
    public Task Up_steps_milliseconds_by_ten() => Headless.Run(() =>
    {
        var editor = new DurationEditor(Ms(200));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);
        editor.Part<TextBox>("NumberBox").Focus();
        Ui.Settle();

        window.Press(Avalonia.Input.Key.Up);

        events.Commits.ShouldBe([Ms(210)]);
    });
}

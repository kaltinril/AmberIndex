using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>transition</c> editor: duration, delay and timing function, each change committing the whole transition.</summary>
public sealed class TransitionEditorTests
{
    [Fact]
    public Task Each_part_commits_the_whole_transition() => Headless.Run(() =>
    {
        var sample = Samples.Get<TokenTransition>("transition");
        var editor = new TransitionEditor(sample);
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);
        var ms300 = new TokenDuration(300, TokenDurationUnit.Milliseconds);
        var delay = new TokenDuration(0, TokenDurationUnit.Seconds);

        window.Enter(editor.Part<DurationEditor>("DurationEditor").Part<TextBox>("NumberBox"), "300");
        editor.Part<DurationEditor>("DelayEditor").Part<ComboBox>("UnitBox").SelectedIndex = 1;
        Ui.Settle();
        editor.Part<ComboBox>("PresetBox").SelectedIndex = 3;
        Ui.Settle();

        events.Commits.ShouldBe(
        [
            new TokenTransition(ms300, sample.Delay, sample.TimingFunction),
            new TokenTransition(ms300, delay, sample.TimingFunction),
            new TokenTransition(ms300, delay, new TokenCubicBezier(0, 0, 0.58, 1)),
        ]);
    });
}

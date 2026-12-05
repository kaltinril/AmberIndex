using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>
/// The <c>fontWeight</c> editor: a named-weight box and a number field. A weight written as a name stays a name when
/// another named weight is picked; a typed number is written as a number.
/// </summary>
public sealed class FontWeightEditorTests
{
    [Fact]
    public Task Picking_a_named_weight_for_a_named_value_commits_the_spec_name() => Headless.Run(() =>
    {
        var editor = new FontWeightEditor(Samples.Get<TokenFontWeight>("fontWeight"));
        var events = new EditorEvents(editor);
        EditorHost.Show(editor);
        var names = editor.Part<ComboBox>("WeightNameBox");
        names.SelectedIndex.ShouldBe(6);

        names.SelectedIndex = 2;
        Ui.Settle();

        var committed = events.Commits.ShouldHaveSingleItem().ShouldBeOfType<TokenFontWeight>();
        committed.Keyword.ShouldBe("light");
        committed.Value.ShouldBe(300);
        editor.Part<TextBox>("NumberBox").Text.ShouldBe("300");
    });

    [Fact]
    public Task Picking_a_named_weight_for_a_numeric_value_commits_a_number() => Headless.Run(() =>
    {
        var editor = new FontWeightEditor(Samples.Get<TokenFontWeight>("fontWeightNumber"));
        var events = new EditorEvents(editor);
        EditorHost.Show(editor);
        var names = editor.Part<ComboBox>("WeightNameBox");
        names.SelectedIndex.ShouldBe(-1);

        names.SelectedIndex = 6;
        Ui.Settle();

        events.Commits.ShouldBe([new TokenFontWeight(700)]);
    });

    [Fact]
    public Task Typing_a_weight_commits_a_number_and_an_out_of_range_one_is_refused() => Headless.Run(() =>
    {
        var editor = new FontWeightEditor(Samples.Get<TokenFontWeight>("fontWeight"));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "550");
        window.Enter(editor.Part<TextBox>("NumberBox"), "1200");

        events.Commits.ShouldBe([new TokenFontWeight(550)]);
        editor.IsValid.ShouldBeFalse();
        editor.ValidationMessage.ShouldNotBeNull().ShouldContain("from 1 to 1000", Case.Sensitive);
    });

    [Fact]
    public Task A_named_value_shows_the_name_the_file_uses() => Headless.Run(() =>
    {
        var editor = new FontWeightEditor(Samples.Get<TokenFontWeight>("fontWeight"));
        EditorHost.Show(editor);

        var hint = editor.Part<TextBlock>("KeywordText");
        hint.IsEffectivelyVisible.ShouldBeTrue();
        hint.Text.ShouldNotBeNull().ShouldContain("bold", Case.Sensitive);

        editor.Value = new TokenFontWeight(450);
        Ui.Settle();
        hint.IsEffectivelyVisible.ShouldBeFalse();
    });
}

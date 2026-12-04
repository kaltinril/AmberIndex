using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>dimension</c> editor: a number field and a px or rem unit box; the number is never converted.</summary>
public sealed class DimensionEditorTests
{
    [Fact]
    public Task Typing_a_number_commits_it_in_the_current_unit() => Headless.Run(() =>
    {
        var editor = new DimensionEditor(Samples.Px(16));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "24");

        events.Commits.ShouldBe([Samples.Px(24)]);
    });

    [Fact]
    public Task Choosing_another_unit_keeps_the_number() => Headless.Run(() =>
    {
        var editor = new DimensionEditor(Samples.Px(16));
        var events = new EditorEvents(editor);
        EditorHost.Show(editor);
        var unit = editor.Part<ComboBox>("UnitBox");
        unit.SelectedIndex.ShouldBe(0);

        unit.SelectedIndex = 1;
        Ui.Settle();

        events.Commits.ShouldBe([new TokenDimension(16, TokenDimensionUnit.Rem)]);
    });

    [Fact]
    public Task Typing_a_number_with_a_unit_commits_both_once() => Headless.Run(() =>
    {
        var editor = new DimensionEditor(Samples.Px(16));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "1.5rem");

        events.Commits.ShouldBe([new TokenDimension(1.5, TokenDimensionUnit.Rem)]);
        editor.Part<ComboBox>("UnitBox").SelectedIndex.ShouldBe(1);
        editor.Part<TextBox>("NumberBox").Text.ShouldBe("1.5");
    });

    [Fact]
    public Task Dragging_previews_dimensions_and_commits_one() => Headless.Run(() =>
    {
        var editor = new DimensionEditor(Samples.Px(16));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Drag(editor.Part<Border>("ScrubHandle"), 8);

        events.Previews.ShouldNotBeEmpty();
        events.Previews.ShouldAllBe(p => p is TokenDimension);
        events.Commits.ShouldBe([Samples.Px(24)]);
    });

    [Fact]
    public Task Invalid_text_commits_nothing_and_says_why() => Headless.Run(() =>
    {
        var editor = new DimensionEditor(Samples.Px(16));
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        window.Enter(editor.Part<TextBox>("NumberBox"), "16pt");

        events.Commits.ShouldBeEmpty();
        editor.IsValid.ShouldBeFalse();
    });
}

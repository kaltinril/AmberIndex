using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>shadow</c> editor: layers to edit, add, remove and reorder, each change committing every layer.</summary>
public sealed class ShadowEditorTests
{
    private static readonly TokenShadow Sample = Samples.Get<TokenShadow>("shadow");

    private static (ShadowEditor Editor, EditorEvents Events, Window Window) Show()
    {
        var editor = new ShadowEditor(Sample);
        var events = new EditorEvents(editor);
        return (editor, events, EditorHost.Show(editor, height: 1400));
    }

    private static TokenShadowItem With(TokenShadowItem item, TokenDimension? blur = null, bool? inset = null) =>
        new(item.Color, item.OffsetX, item.OffsetY, blur ?? item.Blur, item.Spread, inset ?? item.Inset);

    [Fact]
    public Task Editing_a_layers_blur_or_inset_commits_every_layer() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var first = Sample.Shadows[0];
        var second = Sample.Shadows[1];

        window.Enter(editor.Parts<DimensionEditor>("BlurEditor")[0].Part<TextBox>("NumberBox"), "16");
        window.Click(editor.Parts<CheckBox>("InsetBox")[0]);

        events.Commits.ShouldBe(
        [
            new TokenShadow(With(first, blur: Samples.Px(16)), second),
            new TokenShadow(With(first, blur: Samples.Px(16), inset: true), second),
        ]);
        editor.Parts<CheckBox>("InsetBox")[1].IsChecked.ShouldBe(true);
    });

    [Fact]
    public Task Adding_removing_and_reordering_layers() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();
        var first = Sample.Shadows[0];
        var second = Sample.Shadows[1];
        var added = new TokenShadowItem(Samples.Srgb(0, 0, 0, 0.25), Samples.Px(0), Samples.Px(2), Samples.Px(4), Samples.Px(0));

        window.Click(editor.Part<Button>("AddLayerButton"));
        window.Click(editor.Parts<Button>("MoveLayerUpButton")[1]);
        window.Click(editor.Parts<Button>("RemoveLayerButton")[2]);

        events.Commits.ShouldBe(
        [
            new TokenShadow(first, second, added),
            new TokenShadow(second, first, added),
            new TokenShadow(second, first),
        ]);
        editor.Parts<Border>("LayerCard").Count.ShouldBe(2);
        editor.Parts<Button>("MoveLayerUpButton")[0].IsEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task Removing_a_layer_with_a_refused_entry_clears_its_message() => Headless.Run(() =>
    {
        var (editor, events, window) = Show();

        window.Enter(editor.Parts<DimensionEditor>("BlurEditor")[1].Part<TextBox>("NumberBox"), "soft");
        editor.IsValid.ShouldBeFalse();
        window.Click(editor.Parts<Button>("RemoveLayerButton")[1]);

        events.Commits.ShouldBe([new TokenShadow(Sample.Shadows[0])]);
        editor.IsValid.ShouldBeTrue();
        editor.Parts<TextBlock>("ValidationText")[0].IsVisible.ShouldBeFalse();
    });

    [Fact]
    public Task The_last_layer_cannot_be_removed() => Headless.Run(() =>
    {
        var editor = new ShadowEditor(new TokenShadow(Sample.Shadows[0]));
        EditorHost.Show(editor);

        editor.Part<Button>("RemoveLayerButton").IsEnabled.ShouldBeFalse();
    });

    [Fact]
    public Task The_preview_shows_every_layer() => Headless.Run(() =>
    {
        var (editor, _, _) = Show();

        var preview = editor.Part<Border>("ShadowPreview");
        preview.BoxShadow.Count.ShouldBe(2);
        preview.BoxShadow[1].IsInset.ShouldBeTrue();
        preview.BoxShadow[0].Blur.ShouldBe(12);
        new[] { preview.BoxShadow[0].OffsetY, preview.BoxShadow[1].OffsetY }.ShouldBe([4.0, 1.0]);
    });
}

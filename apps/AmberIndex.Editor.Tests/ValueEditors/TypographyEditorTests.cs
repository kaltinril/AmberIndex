using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.Media;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The <c>typography</c> editor: family, size, weight, letter spacing and line height, with a live sample.</summary>
public sealed class TypographyEditorTests
{
    private static readonly TokenTypography Sample = Samples.Get<TokenTypography>("typography");

    [Fact]
    public Task Each_part_commits_the_whole_typography() => Headless.Run(() =>
    {
        var editor = new TypographyEditor(Sample);
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor, height: 1200);
        var family = Sample.FontFamily;
        var px18 = Samples.Px(18);
        var bold = new TokenFontWeight(700);

        window.Enter(editor.Part<DimensionEditor>("FontSizeEditor").Part<TextBox>("NumberBox"), "18");
        editor.Part<ComboBox>("WeightNameBox").SelectedIndex = 6;
        Ui.Settle();
        window.Enter(editor.Part<DimensionEditor>("LetterSpacingEditor").Part<TextBox>("NumberBox"), "0.5");
        window.Enter(editor.Part<NumberEditor>("LineHeightEditor").Part<TextBox>("NumberBox"), "1.5");
        window.Enter(editor.Part<TextBox>("AddFontBox"), "Arial");

        events.Commits.ShouldBe(
        [
            new TokenTypography(family, px18, Sample.FontWeight, Sample.LetterSpacing, 1.4),
            new TokenTypography(family, px18, bold, Sample.LetterSpacing, 1.4),
            new TokenTypography(family, px18, bold, Samples.Px(0.5), 1.4),
            new TokenTypography(family, px18, bold, Samples.Px(0.5), 1.5),
            new TokenTypography(new TokenFontFamily("Inter", "sans-serif", "Arial"), px18, bold, Samples.Px(0.5), 1.5),
        ]);
    });

    [Fact]
    public Task The_sample_text_uses_the_size_weight_spacing_and_line_height() => Headless.Run(() =>
    {
        var editor = new TypographyEditor(Sample);
        EditorHost.Show(editor, height: 1200);

        var text = editor.Part<TextBlock>("SampleText");
        text.Text.ShouldNotBeNull().ShouldContain("quick brown fox", Case.Sensitive);
        text.FontSize.ShouldBe(16);
        text.FontWeight.ShouldBe((FontWeight)600);
        text.LineHeight.ShouldBe(16 * 1.4, 0.0001);

        editor.Value = new TokenTypography(Sample.FontFamily, new TokenDimension(1.5, TokenDimensionUnit.Rem), new TokenFontWeight(300), Sample.LetterSpacing, 1.2);
        Ui.Settle();
        text.FontSize.ShouldBe(24);
        text.FontWeight.ShouldBe((FontWeight)300);
    });
}

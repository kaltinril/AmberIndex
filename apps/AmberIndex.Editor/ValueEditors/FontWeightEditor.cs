namespace AmberIndex.Editor.ValueEditors;

using System.Linq;
using Avalonia.Controls;

/// <summary>
/// The <c>fontWeight</c> editor: a drop-down of the spec's named weights and a <see cref="NumberField"/> for any weight
/// from 1 to 1000. A weight the file writes as a name stays a name when another named weight is picked; a typed number
/// is written as a number.
/// </summary>
public sealed class FontWeightEditor : ValueEditor<TokenFontWeight>
{
    private readonly ComboBox names;
    private readonly NumberField number;
    private readonly TextBlock keyword;
    private bool showing;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public FontWeightEditor(TokenFontWeight value)
        : base(value)
    {
        names = EditorUi.Combo("WeightNameBox", "Named weight", FontWeightNames.Standard.Select(s => s.Caption));
        names.PlaceholderText = "Custom weight";
        names.SelectionChanged += (_, _) =>
        {
            if (!showing && names.SelectedIndex >= 0)
            {
                var (weight, name, _) = FontWeightNames.Standard[names.SelectedIndex];
                Commit(TypedValue.Keyword is not null ? FontWeightNames.Keyword(name, weight) : new TokenFontWeight(weight));
            }
        };
        number = Track(new NumberField { AccessibleName = "Weight", Minimum = 1, Maximum = 1000, Step = 100, DragStep = 1 });
        number.ValueCommitted += (_, e) => TryCommit(() => new TokenFontWeight(e.Value));
        number.ValuePreview += (_, e) => TryPreview(() => new TokenFontWeight(e.Value));
        keyword = new TextBlock { Name = "KeywordText", Classes = { "ve-hint" } };
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(EditorUi.Row((names, EditorUi.Star), (number, EditorUi.Pixels(96))));
        panel.Children.Add(keyword);
        Body = panel;
        FormMaxWidth = 360;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "fontWeight";

    private protected override void Show(TokenFontWeight value)
    {
        showing = true;
        number.Value = value.Value;
        names.SelectedIndex = FontWeightNames.IndexOf(value.Value);
        keyword.IsVisible = value.Keyword is not null;
        keyword.Text = value.Keyword is { } name ? $"Written as \"{name}\"" : null;
        showing = false;
    }
}

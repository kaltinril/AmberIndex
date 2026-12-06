namespace AmberIndex.Editor.ValueEditors;

/// <summary>
/// The <c>dimension</c> editor: a <see cref="NumberField"/> and a <c>px</c> or <c>rem</c> box. Changing the unit keeps the
/// number (the spec leaves the size of a rem to the platform); typing <c>1.5rem</c> sets both.
/// </summary>
public sealed class DimensionEditor : ValueEditor<TokenDimension>
{
    private static readonly string[] UnitNames = ["px", "rem"];

    private readonly NumberField number;
    private readonly Avalonia.Controls.ComboBox unit;
    private bool showing;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public DimensionEditor(TokenDimension value)
        : base(value)
    {
        number = Track(new NumberField { AccessibleName = "Size", Suffixes = UnitNames });
        number.ValueCommitted += (_, e) => TryCommit(() => new TokenDimension(e.Value, e.Suffix is { } suffix ? UnitOf(suffix) : TypedValue.Unit));
        number.ValuePreview += (_, e) => TryPreview(() => new TokenDimension(e.Value, TypedValue.Unit));
        unit = EditorUi.Combo("UnitBox", "Unit", UnitNames);
        unit.SelectionChanged += (_, _) =>
        {
            if (!showing && unit.SelectedIndex >= 0)
            {
                TryCommit(() => new TokenDimension(TypedValue.Value, (TokenDimensionUnit)unit.SelectedIndex));
            }
        };
        Body = EditorUi.Row((number, EditorUi.Star), (unit, EditorUi.Pixels(66)));
        FormMaxWidth = 260;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "dimension";

    /// <summary>Gets or sets the short label on the number field's drag handle, such as <c>X</c>.</summary>
    public string? Label
    {
        get => number.Label;
        set => number.Label = value;
    }

    /// <summary>Gets or sets the number field's name for screen readers.</summary>
    public string? AccessibleName
    {
        get => number.AccessibleName;
        set
        {
            number.AccessibleName = value;
            EditorUi.Describe(unit, (value ?? "Size") + " unit");
        }
    }

    private static TokenDimensionUnit UnitOf(string suffix) => suffix == "rem" ? TokenDimensionUnit.Rem : TokenDimensionUnit.Px;

    private protected override void Show(TokenDimension value)
    {
        showing = true;
        var px = value.Unit == TokenDimensionUnit.Px;
        number.Step = px ? 1 : 0.1;
        number.DragStep = px ? 1 : 0.01;
        number.Value = value.Value;
        unit.SelectedIndex = (int)value.Unit;
        showing = false;
    }
}

namespace AmberIndex.Editor.ValueEditors;

/// <summary>
/// The <c>duration</c> editor: a <see cref="NumberField"/> and an <c>ms</c> or <c>s</c> box. Changing the unit keeps the
/// number; typing <c>0.5s</c> sets both.
/// </summary>
public sealed class DurationEditor : ValueEditor<TokenDuration>
{
    private static readonly string[] UnitNames = ["ms", "s"];

    private readonly NumberField number;
    private readonly Avalonia.Controls.ComboBox unit;
    private bool showing;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public DurationEditor(TokenDuration value)
        : base(value)
    {
        number = Track(new NumberField { AccessibleName = "Duration", Suffixes = UnitNames });
        number.ValueCommitted += (_, e) => TryCommit(() => new TokenDuration(e.Value, e.Suffix is { } suffix ? UnitOf(suffix) : TypedValue.Unit));
        number.ValuePreview += (_, e) => TryPreview(() => new TokenDuration(e.Value, TypedValue.Unit));
        unit = EditorUi.Combo("UnitBox", "Duration unit", UnitNames);
        unit.SelectionChanged += (_, _) =>
        {
            if (!showing && unit.SelectedIndex >= 0)
            {
                TryCommit(() => new TokenDuration(TypedValue.Value, (TokenDurationUnit)unit.SelectedIndex));
            }
        };
        Body = EditorUi.Row((number, EditorUi.Star), (unit, EditorUi.Pixels(66)));
        FormMaxWidth = 260;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "duration";

    /// <summary>Gets or sets the short label on the number field's drag handle.</summary>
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
            EditorUi.Describe(unit, (value ?? "Duration") + " unit");
        }
    }

    private static TokenDurationUnit UnitOf(string suffix) => suffix == "s" ? TokenDurationUnit.Seconds : TokenDurationUnit.Milliseconds;

    private protected override void Show(TokenDuration value)
    {
        showing = true;
        var ms = value.Unit == TokenDurationUnit.Milliseconds;
        number.Step = ms ? 10 : 0.1;
        number.DragStep = ms ? 1 : 0.01;
        number.Value = value.Value;
        unit.SelectedIndex = (int)value.Unit;
        showing = false;
    }
}

namespace AmberIndex.Editor.ValueEditors;

using System;

/// <summary>The <c>number</c> editor: one <see cref="NumberField"/>.</summary>
public sealed class NumberEditor : ValueEditor<double>
{
    private readonly NumberField number;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    /// <param name="value">A finite number.</param>
    public NumberEditor(double value)
        : base(value)
    {
        number = Track(new NumberField { AccessibleName = "Value", Step = 1, DragStep = Math.Abs(value) < 10 ? 0.01 : 1 });
        number.ValueCommitted += (_, e) => Commit(e.Value);
        number.ValuePreview += (_, e) => RaisePreview(e.Value);
        Body = number;
        FormMaxWidth = 260;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "number";

    /// <summary>Gets the number field, for a composite editor to label.</summary>
    internal NumberField Field => number;

    private protected override double Convert(object value) => value switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        _ => base.Convert(value),
    };

    private protected override void Show(double value) => number.Value = value;
}

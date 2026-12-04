namespace AmberIndex.Editor.ValueEditors;

/// <summary>The <c>transition</c> editor (spec 9.5): duration, delay and the timing curve with its presets.</summary>
public sealed class TransitionEditor : ValueEditor<TokenTransition>
{
    private readonly DurationEditor duration;
    private readonly DurationEditor delay;
    private readonly CubicBezierEditor timing;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public TransitionEditor(TokenTransition value)
        : base(value)
    {
        duration = Track(new DurationEditor(value.Duration) { Name = "DurationEditor", AccessibleName = "Duration" });
        duration.ValueCommitted += (_, e) => TryCommit(() => new TokenTransition((TokenDuration)e.Value, TypedValue.Delay, TypedValue.TimingFunction));
        duration.ValuePreview += (_, e) => RaisePreview(new TokenTransition((TokenDuration)e.Value, TypedValue.Delay, TypedValue.TimingFunction));
        delay = Track(new DurationEditor(value.Delay) { Name = "DelayEditor", AccessibleName = "Delay" });
        delay.ValueCommitted += (_, e) => TryCommit(() => new TokenTransition(TypedValue.Duration, (TokenDuration)e.Value, TypedValue.TimingFunction));
        delay.ValuePreview += (_, e) => RaisePreview(new TokenTransition(TypedValue.Duration, (TokenDuration)e.Value, TypedValue.TimingFunction));
        timing = Track(new CubicBezierEditor(value.TimingFunction) { Name = "TimingEditor" });
        timing.ValueCommitted += (_, e) => TryCommit(() => new TokenTransition(TypedValue.Duration, TypedValue.Delay, (TokenCubicBezier)e.Value));
        timing.ValuePreview += (_, e) => RaisePreview(new TokenTransition(TypedValue.Duration, TypedValue.Delay, (TokenCubicBezier)e.Value));

        var grid = new PropertyGrid(64);
        grid.Add("Duration", duration).HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        grid.Add("Delay", delay).HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        grid.Add("Timing", timing);
        duration.Width = 220;
        delay.Width = 220;
        Body = grid;
        FormMaxWidth = 540;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "transition";

    private protected override void Show(TokenTransition value)
    {
        duration.Value = value.Duration;
        delay.Value = value.Delay;
        timing.Value = value.TimingFunction;
    }
}

namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

/// <summary>
/// A text block that shows some of its letters highlighted (bold, in the accent text color): the palette's matched
/// letters. Set <see cref="Value"/> and <see cref="Highlights"/>, not <see cref="TextBlock.Text"/>.
/// </summary>
public sealed class HighlightedText : TextBlock
{
    /// <summary>Defines the <see cref="Value"/> property.</summary>
    public static readonly StyledProperty<string?> ValueProperty = AvaloniaProperty.Register<HighlightedText, string?>(nameof(Value));

    /// <summary>Defines the <see cref="Highlights"/> property.</summary>
    public static readonly StyledProperty<IReadOnlyList<int>?> HighlightsProperty =
        AvaloniaProperty.Register<HighlightedText, IReadOnlyList<int>?>(nameof(Highlights));

    /// <summary>Gets or sets the text.</summary>
    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Gets or sets the positions of the highlighted letters, in increasing order.</summary>
    public IReadOnlyList<int>? Highlights
    {
        get => GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    /// <inheritdoc/>
    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == HighlightsProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        var text = Value ?? string.Empty;
        var highlights = Highlights;
        var inlines = new InlineCollection();
        if (highlights is null || highlights.Count == 0)
        {
            inlines.Add(new Run(text));
            Inlines = inlines;
            return;
        }

        var start = 0;
        var i = 0;
        while (start < text.Length)
        {
            var highlighted = i < highlights.Count && highlights[i] == start;
            var end = start + 1;
            if (highlighted)
            {
                i++;
                while (end < text.Length && i < highlights.Count && highlights[i] == end)
                {
                    i++;
                    end++;
                }
            }
            else
            {
                while (end < text.Length && !(i < highlights.Count && highlights[i] == end))
                {
                    end++;
                }
            }

            var run = new Run(text[start..end]);
            if (highlighted)
            {
                run.FontWeight = FontWeight.Bold;
                run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Amber.AccentText"));
            }

            inlines.Add(run);
            start = end;
        }

        Inlines = inlines;
    }
}

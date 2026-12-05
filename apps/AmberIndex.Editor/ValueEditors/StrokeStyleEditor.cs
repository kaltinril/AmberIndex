namespace AmberIndex.Editor.ValueEditors;

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

/// <summary>
/// The <c>strokeStyle</c> editor (spec 9.3): one of the keyword styles, or a custom dash pattern (dash and gap lengths
/// as dimensions) with a line cap; a preview draws the result.
/// </summary>
public sealed class StrokeStyleEditor : ValueEditor<TokenStrokeStyle>
{
    private const int CustomIndex = 8;

    private static readonly string[] StyleNames = ["solid", "dashed", "dotted", "double", "groove", "ridge", "outset", "inset", "Custom dashes"];
    private static readonly string[] CapNames = ["round", "butt", "square"];

    private readonly ComboBox styleBox;
    private readonly StrokePreview preview;
    private readonly StackPanel dashPanel;
    private readonly StackPanel dashRows = new() { Spacing = 6 };
    private readonly List<DashRow> rows = [];
    private readonly ComboBox lineCap;
    private bool showing;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public StrokeStyleEditor(TokenStrokeStyle value)
        : base(value)
    {
        styleBox = EditorUi.Combo("StyleBox", "Stroke style", StyleNames);
        styleBox.SelectionChanged += (_, _) => OnStylePicked();
        preview = new StrokePreview { Name = "StrokePreview" };
        var previewFrame = new Border { Classes = { "ve-preview" }, Child = preview };

        var add = EditorUi.TextButton("AddDashButton", EditorUi.PlusIcon, "Add", "Add a dash or gap length at the end");
        add.Click += (_, _) => AddDash();
        lineCap = EditorUi.Combo("LineCapBox", "Line cap", CapNames);
        lineCap.SelectionChanged += (_, _) =>
        {
            if (!showing && lineCap.SelectedIndex >= 0 && TypedValue.Keyword is null)
            {
                TryCommit(() => new TokenStrokeStyle(TypedValue.DashArray, (TokenLineCap)lineCap.SelectedIndex));
            }
        };
        dashPanel = new StackPanel { Name = "DashPanel", Spacing = 6 };
        dashPanel.Children.Add(dashRows);
        dashPanel.Children.Add(EditorUi.Row((add, EditorUi.Auto), (new Control(), EditorUi.Star), (EditorUi.Caption("Line cap"), EditorUi.Auto), (lineCap, EditorUi.Pixels(110))));

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(EditorUi.Row((styleBox, EditorUi.Star), (previewFrame, EditorUi.Pixels(140))));
        panel.Children.Add(dashPanel);
        Body = panel;
        FormMaxWidth = 400;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "strokeStyle";

    private protected override void Show(TokenStrokeStyle value)
    {
        showing = true;
        preview.Style = value;
        styleBox.SelectedIndex = value.Keyword is { } keyword ? (int)keyword : CustomIndex;
        dashPanel.IsVisible = value.Keyword is null;
        var dashes = value.DashArray;
        while (rows.Count < dashes.Count)
        {
            var row = new DashRow(this);
            rows.Add(row);
            dashRows.Children.Add(row.Panel);
        }

        while (rows.Count > dashes.Count)
        {
            Untrack(rows[^1].Editor);
            dashRows.Children.Remove(rows[^1].Panel);
            rows.RemoveAt(rows.Count - 1);
        }

        for (var i = 0; i < dashes.Count; i++)
        {
            rows[i].Show(i, dashes[i], dashes.Count);
        }

        if (value.LineCap is { } cap)
        {
            lineCap.SelectedIndex = (int)cap;
        }

        showing = false;
    }

    private void OnStylePicked()
    {
        if (showing || styleBox.SelectedIndex < 0)
        {
            return;
        }

        if (styleBox.SelectedIndex == CustomIndex)
        {
            if (TypedValue.Keyword is not null)
            {
                Commit(new TokenStrokeStyle([new TokenDimension(4, TokenDimensionUnit.Px), new TokenDimension(4, TokenDimensionUnit.Px)], TokenLineCap.Butt));
            }

            return;
        }

        Commit(new TokenStrokeStyle((TokenStrokeStyleKeyword)styleBox.SelectedIndex));
    }

    private void SetDash(int index, TokenDimension dash, bool preview)
    {
        var dashes = TypedValue.DashArray.ToList();
        dashes[index] = dash;
        var cap = TypedValue.LineCap ?? TokenLineCap.Butt;
        if (preview)
        {
            TryPreview(() => new TokenStrokeStyle(dashes, cap));
        }
        else
        {
            TryCommit(() => new TokenStrokeStyle(dashes, cap));
        }
    }

    private void AddDash()
    {
        var dashes = TypedValue.DashArray.ToList();
        dashes.Add(dashes.Count > 0 ? dashes[^1] : new TokenDimension(4, TokenDimensionUnit.Px));
        TryCommit(() => new TokenStrokeStyle(dashes, TypedValue.LineCap ?? TokenLineCap.Butt));
    }

    private void RemoveDash(int index)
    {
        var dashes = TypedValue.DashArray.ToList();
        dashes.RemoveAt(index);
        TryCommit(() => new TokenStrokeStyle(dashes, TypedValue.LineCap ?? TokenLineCap.Butt));
    }

    private sealed class DashRow
    {
        private readonly TextBlock caption;
        private readonly Button remove;
        private int index;

        public DashRow(StrokeStyleEditor owner)
        {
            Editor = owner.Track(new DimensionEditor(new TokenDimension(4, TokenDimensionUnit.Px)) { Name = "DashEditor" });
            Editor.ValueCommitted += (_, e) => owner.SetDash(index, (TokenDimension)e.Value, preview: false);
            Editor.ValuePreview += (_, e) => owner.SetDash(index, (TokenDimension)e.Value, preview: true);
            caption = EditorUi.Caption("Dash");
            remove = EditorUi.IconButton("RemoveDashButton", EditorUi.RemoveIcon, "Remove");
            remove.Click += (_, _) => owner.RemoveDash(index);
            Panel = EditorUi.Row((caption, EditorUi.Pixels(40)), (Editor, EditorUi.Star), (remove, EditorUi.Auto));
            Panel.Margin = new Thickness(0);
        }

        public DimensionEditor Editor { get; }

        public Grid Panel { get; }

        public void Show(int position, TokenDimension dash, int count)
        {
            index = position;
            var name = position % 2 == 0 ? "Dash" : "Gap";
            caption.Text = name;
            Editor.Label = null;
            Editor.AccessibleName = $"{name} {(position / 2) + 1} length";
            Editor.Value = dash;
            EditorUi.Describe(remove, $"Remove {name.ToLowerInvariant()} {(position / 2) + 1}");
            remove.IsEnabled = count > 1;
        }
    }
}

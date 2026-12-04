namespace AmberIndex.Editor.ValueEditors;

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The <c>shadow</c> editor (spec 9.6): one card per layer (color, x and y offsets, blur, spread, inner or drop) to edit,
/// reorder or remove, a button that adds a layer, and a live preview of every layer (a rem as 16 px).
/// </summary>
public sealed class ShadowEditor : ValueEditor<TokenShadow>
{
    private const double RemPixels = 16;

    private static readonly TokenShadowItem NewLayer = new(
        new TokenColor(TokenColorSpace.Srgb, 0, 0, 0, 0.25),
        new TokenDimension(0, TokenDimensionUnit.Px),
        new TokenDimension(2, TokenDimensionUnit.Px),
        new TokenDimension(4, TokenDimensionUnit.Px),
        new TokenDimension(0, TokenDimensionUnit.Px));

    private readonly StackPanel cards = new() { Spacing = 8 };
    private readonly List<LayerCard> layers = [];
    private readonly Border previewBox;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public ShadowEditor(TokenShadow value)
        : base(value)
    {
        previewBox = new Border { Name = "ShadowPreview", Width = 120, Height = 64, CornerRadius = new CornerRadius(10) };
        previewBox[!Border.BackgroundProperty] = previewBox.GetResourceObservable("Amber.Surface").ToBinding();
        var frame = new Border
        {
            Classes = { "ve-preview" },
            Padding = new Thickness(28, 22),
            Child = previewBox,
        };
        ToolTip.SetTip(frame, "Preview of every layer");
        var add = EditorUi.TextButton("AddLayerButton", EditorUi.PlusIcon, "Add layer", "Add a shadow layer at the end");
        add.Click += (_, _) => TryCommit(() => new TokenShadow(Items().Append(NewLayer)));
        add.HorizontalAlignment = HorizontalAlignment.Left;

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(frame);
        panel.Children.Add(cards);
        panel.Children.Add(add);
        Body = panel;
        FormMaxWidth = 560;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "shadow";

    /// <summary>Returns the Avalonia shadows that draw <paramref name="shadow"/>, in file order (the first drawn on top).</summary>
    internal static BoxShadows ToBoxShadows(TokenShadow shadow)
    {
        var items = shadow.Shadows.Select(s => new BoxShadow
        {
            OffsetX = Pixels(s.OffsetX),
            OffsetY = Pixels(s.OffsetY),
            Blur = System.Math.Max(0, Pixels(s.Blur)),
            Spread = Pixels(s.Spread),
            Color = ColorEditor.ToAvalonia(s.Color),
            IsInset = s.Inset,
        }).ToArray();
        return items.Length == 0 ? default : new BoxShadows(items[0], items[1..]);
    }

    private static double Pixels(TokenDimension dimension) => dimension.Unit == TokenDimensionUnit.Rem ? dimension.Value * RemPixels : dimension.Value;

    private List<TokenShadowItem> Items() => [.. TypedValue.Shadows];

    private protected override void Show(TokenShadow value)
    {
        var items = value.Shadows;
        while (layers.Count < items.Count)
        {
            var card = new LayerCard(this, items[layers.Count]);
            layers.Add(card);
            cards.Children.Add(card.Root);
        }

        while (layers.Count > items.Count)
        {
            layers[^1].Untrack();
            cards.Children.Remove(layers[^1].Root);
            layers.RemoveAt(layers.Count - 1);
        }

        for (var i = 0; i < items.Count; i++)
        {
            layers[i].Show(i, items[i], items.Count);
        }

        previewBox.BoxShadow = ToBoxShadows(value);
    }

    private TokenShadow Replace(int index, TokenShadowItem item)
    {
        var items = Items();
        items[index] = item;
        return new TokenShadow(items);
    }

    private void Edit(int index, TokenShadowItem item, bool preview)
    {
        if (preview)
        {
            TryPreview(() =>
            {
                var shadow = Replace(index, item);
                previewBox.BoxShadow = ToBoxShadows(shadow);
                return shadow;
            });
        }
        else
        {
            TryCommit(() => Replace(index, item));
        }
    }

    private void Move(int index, int offset)
    {
        var items = Items();
        (items[index], items[index + offset]) = (items[index + offset], items[index]);
        TryCommit(() => new TokenShadow(items));
    }

    private void Remove(int index)
    {
        var items = Items();
        items.RemoveAt(index);
        TryCommit(() => new TokenShadow(items));
    }

    private sealed class LayerCard
    {
        private readonly ShadowEditor owner;
        private readonly TextBlock title;
        private readonly CheckBox inset;
        private readonly Button up;
        private readonly Button down;
        private readonly Button remove;
        private readonly ColorEditor color;
        private readonly DimensionEditor x;
        private readonly DimensionEditor y;
        private readonly DimensionEditor blur;
        private readonly DimensionEditor spread;
        private int index;
        private TokenShadowItem item;
        private bool showing;

        public LayerCard(ShadowEditor owner, TokenShadowItem start)
        {
            this.owner = owner;
            item = start;
            title = EditorUi.Heading("LAYER");
            title.VerticalAlignment = VerticalAlignment.Center;
            inset = new CheckBox { Name = "InsetBox", Content = "Inner shadow", VerticalAlignment = VerticalAlignment.Center };
            inset.IsCheckedChanged += (_, _) =>
            {
                if (!showing)
                {
                    owner.Edit(index, With(inset: inset.IsChecked == true), preview: false);
                }
            };
            up = EditorUi.IconButton("MoveLayerUpButton", EditorUi.UpIcon, "Move up");
            up.Click += (_, _) => owner.Move(index, -1);
            down = EditorUi.IconButton("MoveLayerDownButton", EditorUi.DownIcon, "Move down");
            down.Click += (_, _) => owner.Move(index, 1);
            remove = EditorUi.IconButton("RemoveLayerButton", EditorUi.DeleteIcon, "Remove layer");
            remove.Click += (_, _) => owner.Remove(index);

            color = owner.Track(new ColorEditor(start.Color) { Name = "ShadowColorEditor", IsCompact = true });
            color.ValueCommitted += (_, e) => owner.Edit(index, With(color: (TokenColor)e.Value), preview: false);
            color.ValuePreview += (_, e) => owner.Edit(index, With(color: (TokenColor)e.Value), preview: true);
            x = Dimension("OffsetXEditor", "X", "Offset x", start.OffsetX, (s, d) => s.With(x: d));
            y = Dimension("OffsetYEditor", "Y", "Offset y", start.OffsetY, (s, d) => s.With(y: d));
            blur = Dimension("BlurEditor", "Blur", "Blur", start.Blur, (s, d) => s.With(blur: d));
            spread = Dimension("SpreadEditor", "Spread", "Spread", start.Spread, (s, d) => s.With(spread: d));

            var grid = new PropertyGrid(56);
            grid.Add("Color", color);
            grid.Add("Offset", EditorUi.Row((x, EditorUi.Star), (y, EditorUi.Star)));
            grid.Add("Size", EditorUi.Row((blur, EditorUi.Star), (spread, EditorUi.Star)));
            var header = EditorUi.Row((title, EditorUi.Star), (inset, EditorUi.Auto), (up, EditorUi.Auto), (down, EditorUi.Auto), (remove, EditorUi.Auto));
            var stack = new StackPanel { Spacing = 8 };
            stack.Children.Add(header);
            stack.Children.Add(grid);
            Root = new Border { Name = "LayerCard", Classes = { "ve-group" }, Child = stack };
        }

        public Border Root { get; }

        public void Untrack()
        {
            owner.Untrack(color);
            owner.Untrack(x);
            owner.Untrack(y);
            owner.Untrack(blur);
            owner.Untrack(spread);
        }

        public void Show(int position, TokenShadowItem value, int count)
        {
            showing = true;
            index = position;
            item = value;
            title.Text = count > 1 ? $"LAYER {position + 1}" : "LAYER";
            inset.IsChecked = value.Inset;
            color.Value = value.Color;
            x.Value = value.OffsetX;
            y.Value = value.OffsetY;
            blur.Value = value.Blur;
            spread.Value = value.Spread;
            var name = $"layer {position + 1}";
            AutomationName(inset, $"Inner shadow, {name}");
            EditorUi.Describe(up, $"Move {name} up");
            EditorUi.Describe(down, $"Move {name} down");
            EditorUi.Describe(remove, $"Remove {name}");
            up.IsEnabled = position > 0;
            down.IsEnabled = position < count - 1;
            remove.IsEnabled = count > 1;
            showing = false;
        }

        private static void AutomationName(Control control, string name) => Avalonia.Automation.AutomationProperties.SetName(control, name);

        private TokenShadowItem With(TokenColor? color = null, TokenDimension? x = null, TokenDimension? y = null, TokenDimension? blur = null, TokenDimension? spread = null, bool? inset = null) =>
            new(color ?? item.Color, x ?? item.OffsetX, y ?? item.OffsetY, blur ?? item.Blur, spread ?? item.Spread, inset ?? item.Inset);

        private DimensionEditor Dimension(string name, string label, string accessibleName, TokenDimension start, System.Func<LayerCard, TokenDimension, TokenShadowItem> with)
        {
            var editor = owner.Track(new DimensionEditor(start) { Name = name, Label = label, AccessibleName = accessibleName });
            editor.ValueCommitted += (_, e) => owner.Edit(index, with(this, (TokenDimension)e.Value), preview: false);
            editor.ValuePreview += (_, e) => owner.Edit(index, with(this, (TokenDimension)e.Value), preview: true);
            return editor;
        }
    }
}

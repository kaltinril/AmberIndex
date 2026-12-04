namespace AmberIndex.Editor.ValueEditors;

using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

/// <summary>
/// The <c>fontFamily</c> editor: the names in fallback order, each renamed in place, moved up or down or removed, and a
/// box that adds a name at the end. One name is written as a string, several as an array, by the library.
/// </summary>
public sealed class FontFamilyEditor : ValueEditor<TokenFontFamily>
{
    private readonly StackPanel rows = new() { Spacing = 4 };
    private readonly List<NameRow> nameRows = [];
    private readonly TextBox addBox;

    /// <summary>Creates the editor showing <paramref name="value"/>.</summary>
    public FontFamilyEditor(TokenFontFamily value)
        : base(value)
    {
        addBox = new TextBox { Name = "AddFontBox", PlaceholderText = "Add a fallback font" };
        EditorUi.Describe(addBox, "Add a fallback font: type its name and press Enter");
        addBox.AddHandler(KeyDownEvent, OnAddKeyDown, RoutingStrategies.Tunnel);
        var addButton = EditorUi.IconButton("AddFontButton", EditorUi.PlusIcon, "Add the font");
        addButton.Click += (_, _) => AddTyped();
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(rows);
        panel.Children.Add(EditorUi.Row((addBox, EditorUi.Star), (addButton, EditorUi.Auto)));
        Body = panel;
        FormMaxWidth = 380;
        Show(value);
    }

    /// <inheritdoc/>
    public override string TokenType => "fontFamily";

    private List<string> Names => [.. TypedValue.Names];

    private protected override void Show(TokenFontFamily value)
    {
        var names = value.Names;
        while (nameRows.Count < names.Count)
        {
            var row = new NameRow(this);
            nameRows.Add(row);
            rows.Children.Add(row.Panel);
        }

        while (nameRows.Count > names.Count)
        {
            rows.Children.Remove(nameRows[^1].Panel);
            nameRows.RemoveAt(nameRows.Count - 1);
        }

        for (var i = 0; i < names.Count; i++)
        {
            nameRows[i].Show(i, names[i], names.Count);
        }
    }

    private void OnAddKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddTyped();
            e.Handled = true;
        }
    }

    private void AddTyped()
    {
        var name = (addBox.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return;
        }

        var names = Names;
        names.Add(name);
        addBox.Text = string.Empty;
        TryCommit(() => new TokenFontFamily([.. names]));
    }

    private void Rename(int index, string name)
    {
        if (name.Length == 0)
        {
            SetProblem("A font name cannot be empty; remove it with its x button instead.");
            return;
        }

        var names = Names;
        names[index] = name;
        TryCommit(() => new TokenFontFamily([.. names]));
    }

    private void Move(int index, int offset)
    {
        var names = Names;
        (names[index], names[index + offset]) = (names[index + offset], names[index]);
        TryCommit(() => new TokenFontFamily([.. names]));
    }

    private void Remove(int index)
    {
        var names = Names;
        names.RemoveAt(index);
        TryCommit(() => new TokenFontFamily([.. names]));
    }

    private sealed class NameRow
    {
        private readonly FontFamilyEditor owner;
        private readonly TextBox box;
        private readonly Button up;
        private readonly Button down;
        private readonly Button remove;
        private int index;
        private string name = string.Empty;

        public NameRow(FontFamilyEditor owner)
        {
            this.owner = owner;
            box = new TextBox { Name = "FontNameBox" };
            box.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            box.LostFocus += (_, _) => CommitText();
            up = EditorUi.IconButton("MoveFontUpButton", EditorUi.UpIcon, "Move up");
            up.Click += (_, _) => owner.Move(index, -1);
            down = EditorUi.IconButton("MoveFontDownButton", EditorUi.DownIcon, "Move down");
            down.Click += (_, _) => owner.Move(index, 1);
            remove = EditorUi.IconButton("RemoveFontButton", EditorUi.RemoveIcon, "Remove");
            remove.Click += (_, _) => owner.Remove(index);
            Panel = EditorUi.Row((box, EditorUi.Star), (up, EditorUi.Auto), (down, EditorUi.Auto), (remove, EditorUi.Auto));
        }

        public Grid Panel { get; }

        public void Show(int position, string fontName, int count)
        {
            index = position;
            if (name != fontName || box.Text != fontName)
            {
                name = fontName;
                box.Text = fontName;
            }

            var label = position == 0 ? "Font" : $"Fallback font {position}";
            EditorUi.Describe(box, $"{label}: {fontName}");
            EditorUi.Describe(up, $"Move {fontName} up");
            EditorUi.Describe(down, $"Move {fontName} down");
            EditorUi.Describe(remove, $"Remove {fontName}");
            up.IsEnabled = position > 0;
            down.IsEnabled = position < count - 1;
            remove.IsEnabled = count > 1;
        }

        private void CommitText()
        {
            var text = (box.Text ?? string.Empty).Trim();
            if (text != name)
            {
                owner.Rename(index, text);
            }
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitText();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && box.Text != name)
            {
                box.Text = name;
                owner.SetProblem(null);
                e.Handled = true;
            }
        }
    }
}

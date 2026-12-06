namespace AmberIndex.Editor;

using System;
using System.Windows.Input;
using AmberIndex.Editor.Core;
using Avalonia.Media;

/// <summary>One choice of a type dropdown: a <c>$type</c>, or <see langword="null"/> for none of its own (inherit).</summary>
/// <param name="Value">The type written, or <see langword="null"/> to write none.</param>
/// <param name="Label">What the dropdown shows.</param>
/// <param name="IconType">The type whose icon the choice shows: its own, or for inherit the type inherited.</param>
public sealed record TypeChoice(string? Value, string Label, string? IconType)
{
    /// <summary>Creates the choice of an explicit type, shown with its own icon.</summary>
    public TypeChoice(string? value, string label)
        : this(value, label, value)
    {
    }

    /// <inheritdoc/>
    public override string ToString() => Label;
}

/// <summary>A row of the inspector's references: a step of the alias chain, or a token that uses the selection.</summary>
public sealed class ReferenceRow
{
    internal ReferenceRow(string path, string? value, bool exists, Action go)
    {
        Path = path;
        Value = exists ? value ?? string.Empty : "missing";
        Exists = exists;
        GoCommand = new DelegateCommand(go, () => exists);
    }

    /// <summary>Gets the token's path.</summary>
    public string Path { get; }

    /// <summary>Gets its value in words, or "missing" for a path no token has.</summary>
    public string Value { get; }

    /// <summary>Gets whether a token has the path.</summary>
    public bool Exists { get; }

    /// <summary>Gets the command that selects and shows the token.</summary>
    public ICommand GoCommand { get; }

    /// <summary>Gets what a screen reader says for the row.</summary>
    public string AccessibleName => "Go to " + Path + (Exists ? ", " + Value : ", missing");
}

/// <summary>A token the alias picker offers: its path, type, value in words and, for a color, its swatch.</summary>
public sealed class AliasCandidate
{
    private readonly Lazy<string> value;

    internal AliasCandidate(TokenNodeViewModel node, Func<string, string?> shownValue)
    {
        Path = node.Path;
        Type = node.Type ?? string.Empty;
        Swatch = TokenColorBrushConverter.Instance.Convert(node.Color, typeof(IBrush), null, System.Globalization.CultureInfo.InvariantCulture) as IBrush;
        value = new Lazy<string>(() => ValueSummary.Format(node.Type, shownValue(node.Path)));
    }

    /// <summary>Gets the token's path.</summary>
    public string Path { get; }

    /// <summary>Gets its type.</summary>
    public string Type { get; }

    /// <summary>Gets its resolved value in words, worked out when first shown.</summary>
    public string Value => value.Value;

    /// <summary>Gets a color token's swatch, or <see langword="null"/>.</summary>
    public IBrush? Swatch { get; }

    /// <summary>Gets whether it has a swatch.</summary>
    public bool HasSwatch => Swatch is not null;

    /// <summary>Gets what a screen reader says for the row.</summary>
    public string AccessibleName => Path + ", " + Type + ", " + Value;
}

/// <summary>A rename by path: the item's old and new dot paths.</summary>
public sealed class RenamedEventArgs(string oldPath, string newPath) : EventArgs
{
    /// <summary>Gets the path before the rename.</summary>
    public string OldPath { get; } = oldPath;

    /// <summary>Gets the path after the rename.</summary>
    public string NewPath { get; } = newPath;
}

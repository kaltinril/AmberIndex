namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;

/// <summary>
/// A row the palette can list: a command (<see cref="CommandPalette.ShowCommands"/> makes these) or one of the
/// integrator's items, such as a token for Go to token (a path with its type).
/// </summary>
/// <param name="title">What the row shows and the search matches first (a command's title, a token's path).</param>
/// <param name="detail">What the row shows beside it, muted (a command's category, a token's type); the search matches it before the title.</param>
public sealed class PaletteItem(string title, string detail)
{
    /// <summary>Gets what the row shows and the search matches first.</summary>
    public string Title { get; } = title ?? throw new ArgumentNullException(nameof(title));

    /// <summary>Gets what the row shows beside the title, muted.</summary>
    public string Detail { get; } = detail ?? throw new ArgumentNullException(nameof(detail));

    /// <summary>Gets the key of the row's icon geometry (an application resource such as <c>Icon.Token</c>), or <see langword="null"/>.</summary>
    public string? IconKey { get; init; }

    /// <summary>Gets whether the row can be chosen; one that cannot is shown dimmed, after those that can.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Gets the shortcut's keys to show as key caps, such as <c>Ctrl</c>, <c>S</c>; empty for none.</summary>
    public IReadOnlyList<string> GestureParts { get; init; } = [];

    /// <summary>Gets whether the title is a path or a value, shown in the monospace face.</summary>
    public bool IsCode { get; init; }

    /// <summary>Gets the integrator's own value for the row, such as the token's path or the command.</summary>
    public object? Tag { get; init; }
}

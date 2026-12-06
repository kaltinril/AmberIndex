namespace AmberIndex.Editor.Shell;

using System.Collections.Generic;

/// <summary>
/// One of the editor's standard commands: its id, title, category and icon. A <see cref="CommandRegistry"/> gives it the
/// platform's shortcuts from <see cref="StandardGestures"/>; the integrator supplies what it does.
/// </summary>
/// <param name="Id">The command's id, such as <c>file.save</c>.</param>
/// <param name="Title">The title the palette and tooltips show.</param>
/// <param name="Category">The group the palette shows beside the title.</param>
/// <param name="IconKey">The key of the command's icon geometry (an application resource), or <see langword="null"/>.</param>
public sealed record StandardCommand(string Id, string Title, string Category, string? IconKey)
{
    /// <summary>Gets New: start an empty token file.</summary>
    public static StandardCommand New { get; } = new("file.new", "New file", "File", "Icon.New");

    /// <summary>Gets Open: open a token file.</summary>
    public static StandardCommand Open { get; } = new("file.open", "Open...", "File", "Icon.Open");

    /// <summary>Gets Save: write the file back in place.</summary>
    public static StandardCommand Save { get; } = new("file.save", "Save", "File", "Icon.Save");

    /// <summary>Gets Save as: write the file under a new name.</summary>
    public static StandardCommand SaveAs { get; } = new("file.saveAs", "Save as...", "File", "Icon.SaveAs");

    /// <summary>Gets Close: close the file.</summary>
    public static StandardCommand Close { get; } = new("file.close", "Close file", "File", "Icon.Close");

    /// <summary>Gets Undo.</summary>
    public static StandardCommand Undo { get; } = new("edit.undo", "Undo", "Edit", "Icon.Undo");

    /// <summary>Gets Redo.</summary>
    public static StandardCommand Redo { get; } = new("edit.redo", "Redo", "Edit", "Icon.Redo");

    /// <summary>Gets Find: search the tokens.</summary>
    public static StandardCommand Find { get; } = new("edit.find", "Find", "Edit", "Icon.Search");

    /// <summary>Gets Rename the selection.</summary>
    public static StandardCommand Rename { get; } = new("edit.rename", "Rename", "Edit", "Icon.Rename");

    /// <summary>Gets Delete the selection.</summary>
    public static StandardCommand Delete { get; } = new("edit.delete", "Delete", "Edit", "Icon.Delete");

    /// <summary>Gets Duplicate the selection.</summary>
    public static StandardCommand Duplicate { get; } = new("edit.duplicate", "Duplicate", "Edit", "Icon.Duplicate");

    /// <summary>Gets Copy path: the selection's dotted path to the clipboard.</summary>
    public static StandardCommand CopyPath { get; } = new("edit.copyPath", "Copy path", "Edit", "Icon.Copy");

    /// <summary>Gets Command palette.</summary>
    public static StandardCommand CommandPalette { get; } = new("view.commandPalette", "Command palette", "View", "Icon.Command");

    /// <summary>Gets Go to token: jump to a token by its path.</summary>
    public static StandardCommand GoToToken { get; } = new("go.token", "Go to token...", "Go", "Icon.GoTo");

    /// <summary>Gets Expand all groups.</summary>
    public static StandardCommand ExpandAll { get; } = new("view.expandAll", "Expand all", "View", "Icon.ExpandAll");

    /// <summary>Gets Collapse all groups.</summary>
    public static StandardCommand CollapseAll { get; } = new("view.collapseAll", "Collapse all", "View", "Icon.CollapseAll");

    /// <summary>Gets Toggle theme: switch between light and dark.</summary>
    public static StandardCommand ToggleTheme { get; } = new("view.toggleTheme", "Toggle light or dark theme", "View", "Icon.Moon");

    /// <summary>Gets Toggle the problems panel.</summary>
    public static StandardCommand ToggleProblems { get; } = new("view.toggleProblems", "Toggle problems panel", "View", "Icon.Panel");

    /// <summary>Gets Dismiss: close the open overlay (the palette, a prompt). Not listed in the palette.</summary>
    public static StandardCommand Dismiss { get; } = new("shell.dismiss", "Dismiss", "View", null);

    /// <summary>Gets every standard command, in the palette's order.</summary>
    public static IReadOnlyList<StandardCommand> All { get; } =
    [
        New, Open, Save, SaveAs, Close, Undo, Redo, Find, Rename, Delete, Duplicate, CopyPath, CommandPalette, GoToToken,
        ExpandAll, CollapseAll, ToggleTheme, ToggleProblems, Dismiss,
    ];
}

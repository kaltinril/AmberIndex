namespace AmberIndex.Editor;

using System.Threading.Tasks;

/// <summary>
/// The steps of the desktop head's off-screen <c>--snapshot</c> run, applied in this order through the view model's own
/// commands (the ones the buttons run), so the snapshot shows what the same clicks would.
/// </summary>
internal sealed class SnapshotScript
{
    /// <summary>Gets whether to open a file through the file access first, as the Open button does.</summary>
    public bool Open { get; init; }

    /// <summary>Gets how many files to add on top after the open, as Add layer does each.</summary>
    public int AddLayers { get; init; }

    /// <summary>Gets whether to start a new file, as the New button does, instead of opening one.</summary>
    public bool New { get; init; }

    /// <summary>Gets the token or group path to select, if any.</summary>
    public string? Select { get; init; }

    /// <summary>Gets the index of the problem to pick in the problems list, if any.</summary>
    public int? JumpToError { get; init; }

    /// <summary>Gets the text to type into the value box and apply, if any.</summary>
    public string? EditValue { get; init; }

    /// <summary>Gets the name of a group to add, as the Add group button does, if any.</summary>
    public string? AddGroup { get; init; }

    /// <summary>Gets the name of a token to add, as the Add token button does, with the type, value and description below.</summary>
    public string? AddToken { get; init; }

    /// <summary>Gets the type typed into the add form for <see cref="AddToken"/>, if any.</summary>
    public string? TokenType { get; init; }

    /// <summary>Gets the value typed into the add form for <see cref="AddToken"/>, if any.</summary>
    public string? TokenValue { get; init; }

    /// <summary>Gets the description typed into the add form for <see cref="AddToken"/>, if any.</summary>
    public string? TokenDescription { get; init; }

    /// <summary>
    /// Gets the new name for the selection, as the Rename button applies it, if any; when the rename lists references it
    /// rewrites, the step answers Apply, so the snapshot shows the renamed file.
    /// </summary>
    public string? Rename { get; init; }

    /// <summary>Gets whether to delete the selection, as the Delete button does.</summary>
    public bool Delete { get; init; }

    /// <summary>Gets whether to save as, as the Save as button does; the head answers the save picker itself.</summary>
    public bool SaveAs { get; init; }

    /// <summary>Gets whether to save, as the Save button does.</summary>
    public bool Save { get; init; }

    /// <summary>Runs the steps.</summary>
    /// <returns>
    /// <see langword="false"/> when a file to open did not open (or the new file did not start), so the snapshot would
    /// not show what was asked for; the later steps are not run.
    /// </returns>
    public async Task<bool> RunAsync(MainViewModel viewModel)
    {
        if (New && !await viewModel.NewAsync().ConfigureAwait(true))
        {
            return false;
        }

        if (!New && Open && !await viewModel.OpenAsync().ConfigureAwait(true))
        {
            return false;
        }

        for (var i = 0; i < AddLayers; i++)
        {
            if (!await viewModel.AddLayerAsync().ConfigureAwait(true))
            {
                return false;
            }
        }

        var editor = viewModel.Editor;
        if (Select is { } path)
        {
            editor.Select(path);
        }

        if (JumpToError is { } index && index >= 0 && index < viewModel.Problems.Count)
        {
            viewModel.SelectedProblem = viewModel.Problems[index];
        }

        if (EditValue is { } text)
        {
            viewModel.ValueText = text;
            viewModel.ApplyCommand.Execute(null);
        }

        if (AddGroup is { } group)
        {
            viewModel.AddName = group;
            viewModel.AddGroupCommand.Execute(null);
        }

        if (AddToken is { } token)
        {
            viewModel.AddName = token;
            viewModel.AddType = TokenType ?? string.Empty;

            // As typed into the type's form editor where it has one, else into the raw JSON box.
            if (TokenValue is { } value && TypedValues.Read(viewModel.AddEffectiveType, value) is { } typed)
            {
                viewModel.AddTypedValue = typed;
            }
            else
            {
                viewModel.AddValue = TokenValue ?? string.Empty;
            }
            viewModel.AddDescription = TokenDescription ?? string.Empty;
            viewModel.AddTokenCommand.Execute(null);
        }

        if (Rename is { } name)
        {
            viewModel.RenameText = name;
            var renaming = viewModel.RenameAsync(name);

            // A rename that rewrites references lists them and waits for Apply; the scripted step is the user's answer.
            if (viewModel is { IsPromptOpen: true, PromptIsDestructive: false })
            {
                viewModel.DiscardCommand.Execute(null);
            }

            await renaming.ConfigureAwait(true);
        }

        if (Delete)
        {
            viewModel.DeleteCommand.Execute(null);
        }

        if (SaveAs)
        {
            await viewModel.SaveAsync(saveAs: true).ConfigureAwait(true);
        }

        if (Save)
        {
            await viewModel.SaveAsync(saveAs: false).ConfigureAwait(true);
        }

        return true;
    }
}

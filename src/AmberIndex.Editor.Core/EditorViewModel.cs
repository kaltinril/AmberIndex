using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace AmberIndex.Editor.Core;

/// <summary>The editor's top-level view model: the open token file and its problems.</summary>
public sealed class EditorViewModel : INotifyPropertyChanged
{
    private readonly IFileAccess fileAccess;

    /// <summary>Creates the view model.</summary>
    /// <param name="fileAccess">How the head lets the user pick files.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fileAccess"/> is <see langword="null"/>.</exception>
    public EditorViewModel(IFileAccess fileAccess)
    {
        ArgumentNullException.ThrowIfNull(fileAccess);
        this.fileAccess = fileAccess;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the name of the open file, or <see langword="null"/> when none is open.</summary>
    public string? FileName { get; private set; }

    /// <summary>Gets the open document, or <see langword="null"/> when none is open.</summary>
    public TokenDocument? Document { get; private set; }

    /// <summary>Gets every problem found in the open file, in source order; empty when none is open.</summary>
    public IReadOnlyList<TokenError> Errors => Document?.Errors ?? [];

    /// <summary>Asks the user for a token file and opens it.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="false"/> when the user cancels, leaving the current file open.</returns>
    /// <remarks>
    /// A file whose content has problems (malformed JSON, invalid names, unknown members) still opens; its
    /// problems are listed in <see cref="Errors"/>.
    /// </remarks>
    public async Task<bool> OpenAsync(CancellationToken cancellationToken = default)
    {
        // Resume on the caller's context: PropertyChanged must reach UI bindings on the UI thread.
        var file = await fileAccess.OpenAsync(cancellationToken).ConfigureAwait(true);
        if (file is null)
        {
            return false;
        }

        Document = TokenDocument.Load(file.Content.Span);
        FileName = file.Name;
        OnPropertyChanged(nameof(FileName));
        OnPropertyChanged(nameof(Document));
        OnPropertyChanged(nameof(Errors));
        return true;
    }

    private void OnPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

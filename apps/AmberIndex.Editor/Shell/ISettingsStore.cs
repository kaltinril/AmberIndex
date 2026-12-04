namespace AmberIndex.Editor.Shell;

/// <summary>
/// Where the editor keeps its settings: string values under string keys. The typed helpers are
/// <see cref="SettingsStoreExtensions"/>; the editor's own settings are <see cref="EditorSettings"/>. Implementations: a
/// JSON file (<see cref="JsonSettingsStore"/>, the desktop), the browser's local storage (the browser head) and memory
/// (<see cref="InMemorySettingsStore"/>, tests). A store never throws for content it cannot read or write: settings are
/// a convenience, so a damaged or unwritable store behaves as an empty one.
/// </summary>
public interface ISettingsStore
{
    /// <summary>Gets the value under the key, or <see langword="null"/> when there is none.</summary>
    string? Get(string key);

    /// <summary>Sets the value under the key; <see langword="null"/> removes it.</summary>
    void Set(string key, string? value);

    /// <summary>Writes pending changes where they persist, if the store does not write each change at once.</summary>
    void Flush();
}

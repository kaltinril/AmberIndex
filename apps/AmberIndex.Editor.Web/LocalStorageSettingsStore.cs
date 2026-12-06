namespace AmberIndex.Editor.Web;

using AmberIndex.Editor.Shell;

/// <summary>
/// The browser's settings: each key in the page's local storage (prefixed <c>amberindex.editor.</c>), written at once.
/// Where storage is unavailable (some private windows) settings read as missing and are not kept. The browser keeps no
/// recent files: a browser gives a page no path it could open again.
/// </summary>
internal sealed class LocalStorageSettingsStore : ISettingsStore
{
    public string? Get(string key) => BrowserShell.GetSetting(key);

    public void Set(string key, string? value) => BrowserShell.SetSetting(key, value);

    public void Flush()
    {
    }
}

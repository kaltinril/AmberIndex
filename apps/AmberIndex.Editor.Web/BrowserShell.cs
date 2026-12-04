namespace AmberIndex.Editor.Web;

using System.Runtime.InteropServices.JavaScript;

/// <summary>
/// The JavaScript half of the browser's shell (<c>wwwroot/shell.js</c>, registered under this module name by
/// <c>main.js</c>): local storage for the settings, whether the page runs on a Mac, the shortcuts whose browser
/// defaults the page prevents, and the tab's title.
/// </summary>
internal static partial class BrowserShell
{
    private const string Module = "shell.js";

    /// <summary>Gets a setting from local storage, or <see langword="null"/> when there is none or storage is unavailable.</summary>
    [JSImport("getSetting", Module)]
    public static partial string? GetSetting(string key);

    /// <summary>Sets a setting in local storage; <see langword="null"/> removes it. Does nothing when storage is unavailable.</summary>
    [JSImport("setSetting", Module)]
    public static partial void SetSetting(string key, string? value);

    /// <summary>Gets whether the page runs on a Mac (Cmd shortcuts).</summary>
    [JSImport("isMac", Module)]
    public static partial bool IsMac();

    /// <summary>Sets the tab's title (<c>document.title</c>).</summary>
    [JSImport("setTitle", Module)]
    public static partial void SetTitle(string title);

    /// <summary>Prevents the browser's defaults of these shortcuts (<c>ctrl+s</c>, <c>meta+p</c>), replacing the last list.</summary>
    [JSImport("setReservedShortcuts", Module)]
    public static partial void SetReservedShortcuts([JSMarshalAs<JSType.Array<JSType.String>>] string[] combinations);
}

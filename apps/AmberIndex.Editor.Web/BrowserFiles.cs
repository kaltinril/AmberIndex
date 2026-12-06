namespace AmberIndex.Editor.Web;

using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

/// <summary>
/// The JavaScript half of the browser's file access (<c>wwwroot/files.js</c>, registered under this module name by
/// <c>main.js</c>): what Avalonia's storage provider does not cover.
/// </summary>
internal static partial class BrowserFiles
{
    private const string Module = "files.js";

    /// <summary>Gets whether the browser has the File System Access pickers (Chromium), which give writable handles.</summary>
    [JSImport("hasFileSystemAccess", Module)]
    public static partial bool HasFileSystemAccess();

    /// <summary>
    /// Asks for a file through a file input and reads it: <c>{ name, bytes }</c>, <c>{ name, tooLarge: true }</c> for a
    /// file larger than <paramref name="maxSize"/> bytes (refused before and while it is read), or <see langword="null"/>
    /// when the user cancels.
    /// </summary>
    [JSImport("pickFile", Module)]
    public static partial Task<JSObject?> PickFileAsync(string accept, [JSMarshalAs<JSType.Number>] long maxSize);

    /// <summary>Downloads a copy of the bytes under the given name.</summary>
    [JSImport("download", Module)]
    public static partial void Download(string name, [JSMarshalAs<JSType.MemoryView>] Span<byte> content);

    /// <summary>Turns the browser's leave-this-page question on or off.</summary>
    [JSImport("setUnsavedChanges", Module)]
    public static partial void SetUnsavedChanges(bool unsaved);
}

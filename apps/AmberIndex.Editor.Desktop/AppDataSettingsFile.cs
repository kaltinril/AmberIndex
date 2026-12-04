namespace AmberIndex.Editor.Desktop;

using System;
using System.IO;
using System.Text;
using AmberIndex.Editor.Shell;

/// <summary>
/// The desktop's settings file, <c>AmberIndex/editor-settings.json</c> in the user's application data folder
/// (<c>%APPDATA%</c> on Windows, <c>~/.config</c> on Linux, <c>~/Library/Application Support</c> on macOS). A save writes
/// a temporary file beside it and moves it over the old one, so a crash mid-write leaves the old settings. A system that
/// reports no application data folder (no home folder) keeps no settings.
/// </summary>
internal sealed class AppDataSettingsFile : ISettingsFile
{
    private readonly string? path;

    public AppDataSettingsFile()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        path = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "AmberIndex", "editor-settings.json");
    }

    public string? Read() => path is not null && File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;

    public void Write(string content)
    {
        if (path is null)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }
}

namespace AmberIndex.Editor.Desktop;

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// The operating system's own save-file dialog, without a package (T21.1.2), beside <see cref="NativeOpenDialog"/> and
/// built the same way: comdlg32 on Windows, zenity or kdialog on Linux, and AppleScript's <c>choose file name</c> (the
/// system's NSSavePanel) on macOS. Each asks before replacing an existing file. Native AOT safe for the same reasons.
/// </summary>
internal static class NativeSaveDialog
{
    private const string Title = "Save the token file as";

    /// <summary>
    /// Shows the dialog offering <paramref name="suggestedName"/> and returns the chosen path, or <see langword="null"/>
    /// when the user cancels.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">The system has no dialog this head can show (Linux without zenity or kdialog).</exception>
    public static Task<string?> ChooseAsync(string suggestedName, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            return NativeOpenDialog.RunOnDialogThread(() => ShowWindowsDialog(suggestedName), "Save file dialog");
        }

        return OperatingSystem.IsMacOS() ? ChooseOnMacAsync(suggestedName, cancellationToken) : ChooseOnLinuxAsync(suggestedName, cancellationToken);
    }

    /// <summary>
    /// Writes <paramref name="text"/> as one AppleScript string literal, so a quote or backslash in a file name stays part of
    /// the name instead of ending the string (and running what follows as script).
    /// </summary>
    internal static string AppleScriptText(string text) =>
        "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string? ShowWindowsDialog(string suggestedName)
    {
        const int MaxPath = 32_768;
        const int OverwritePrompt = 0x2;
        const int PathMustExist = 0x800;
        const int NoChangeDirectory = 0x8;
        const int Explorer = 0x80000;

        // No default extension: the documented lpstrDefExt appends only its first three characters (".jso" for "json"), so a
        // name typed without an extension is saved as typed. The suggested name carries one.
        var filter = Marshal.StringToHGlobalUni(NativeOpenDialog.WindowsFilter);
        var title = Marshal.StringToHGlobalUni(Title);
        var file = Marshal.AllocHGlobal(MaxPath * sizeof(char));
        try
        {
            // The buffer starts with the suggested name, which the dialog shows in its name box.
            var name = suggestedName.Length < MaxPath ? suggestedName : string.Empty;
            Marshal.Copy(name.ToCharArray(), 0, file, name.Length);
            Marshal.WriteInt16(file, name.Length * sizeof(char), 0);
            var dialog = new NativeOpenDialog.OpenFileName
            {
                StructSize = Marshal.SizeOf<NativeOpenDialog.OpenFileName>(),
                Filter = filter,
                FilterIndex = 1,
                File = file,
                MaxFile = MaxPath,
                Title = title,
                Flags = OverwritePrompt | PathMustExist | NoChangeDirectory | Explorer,
            };

            var chosen = GetSaveFileName(ref dialog) != 0;
            return NativeOpenDialog.WindowsResult(chosen, chosen ? Marshal.PtrToStringUni(file) : null, chosen ? 0 : NativeOpenDialog.CommDlgExtendedError());
        }
        finally
        {
            Marshal.FreeHGlobal(file);
            Marshal.FreeHGlobal(title);
            Marshal.FreeHGlobal(filter);
        }
    }

    private static async Task<string?> ChooseOnLinuxAsync(string suggestedName, CancellationToken cancellationToken)
    {
        // zenity (GNOME and most desktops) first, then kdialog (KDE), as for opening. GTK 3 zenity asks before replacing a
        // file only with --confirm-overwrite; later versions always ask and ignore the option with a warning on stderr.
        string[] zenity =
        [
            "--file-selection", "--save", "--confirm-overwrite", "--title=" + Title, "--filename=" + suggestedName,
            "--file-filter=Token files | *.tokens.json *.json", "--file-filter=All files | *",
        ];
        var chosen = await NativeOpenDialog.TryRunAsync("zenity", zenity, cancellationToken).ConfigureAwait(false);
        if (chosen.Started)
        {
            return chosen.Path;
        }

        chosen = await NativeOpenDialog.TryRunAsync("kdialog", ["--title", Title, "--getsavefilename", suggestedName, "*.tokens.json *.json|Token files"], cancellationToken).ConfigureAwait(false);
        return chosen.Started
            ? chosen.Path
            : throw new PlatformNotSupportedException("No save file dialog: install zenity or kdialog.");
    }

    private static async Task<string?> ChooseOnMacAsync(string suggestedName, CancellationToken cancellationToken)
    {
        // Exits 0 with the POSIX path, or 1 when the user cancels (AppleScript error -128).
        var script = "POSIX path of (choose file name with prompt " + AppleScriptText(Title) + " default name " + AppleScriptText(suggestedName) + ")";
        var chosen = await NativeOpenDialog.TryRunAsync("osascript", ["-e", script], cancellationToken).ConfigureAwait(false);
        return chosen.Started ? chosen.Path : throw new PlatformNotSupportedException("osascript is missing, so no save file dialog can be shown.");
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetSaveFileNameW", SetLastError = true)]
    private static extern int GetSaveFileName(ref NativeOpenDialog.OpenFileName dialog);
}

namespace AmberIndex.Editor.Desktop;

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// The operating system's own open-file dialog, without a package (T04.3.2): comdlg32 on Windows, zenity or kdialog
/// on Linux, and AppleScript's <c>choose file</c> (the system's NSOpenPanel) on macOS. Nothing here uses reflection or
/// runtime marshalling beyond blittable structs, so it is Native AOT safe. The save dialog (<see cref="NativeSaveDialog"/>)
/// shares its helpers.
/// </summary>
internal static class NativeOpenDialog
{
    /// <summary>
    /// The Windows dialogs' file types: pairs of a description and a pattern, each ending in a null character, and the list
    /// in a second one.
    /// </summary>
    internal const string WindowsFilter = "Token files (*.tokens.json, *.json)\0*.tokens.json;*.json\0All files (*.*)\0*.*\0";

    private const string Title = "Open a token file";

    /// <summary>Shows the dialog and returns the chosen file's path, or <see langword="null"/> when the user cancels.</summary>
    /// <exception cref="PlatformNotSupportedException">The system has no dialog this head can show (Linux without zenity or kdialog).</exception>
    public static Task<string?> ChooseAsync(CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            return RunOnDialogThread(ShowWindowsDialog, "Open file dialog");
        }

        return OperatingSystem.IsMacOS() ? ChooseOnMacAsync(cancellationToken) : ChooseOnLinuxAsync(cancellationToken);
    }

    // The common dialogs want a single-threaded apartment and block their thread while open, so each gets a thread of its
    // own; the game thread keeps drawing, and the editor resumes on it through the game loop's synchronization context.
    internal static Task<string?> RunOnDialogThread(Func<string?> showDialog, string threadName)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                result.SetResult(showDialog());
            }
            catch (Exception exception)
            {
                result.SetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = threadName,
        };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
        return result.Task;
    }

    private static string? ShowWindowsDialog()
    {
        const int MaxPath = 32_768;
        const int FileMustExist = 0x1000;
        const int PathMustExist = 0x800;
        const int NoChangeDirectory = 0x8;
        const int Explorer = 0x80000;

        var filter = Marshal.StringToHGlobalUni(WindowsFilter);
        var title = Marshal.StringToHGlobalUni(Title);
        var file = Marshal.AllocHGlobal(MaxPath * sizeof(char));
        try
        {
            Marshal.WriteInt16(file, 0);
            var dialog = new OpenFileName
            {
                StructSize = Marshal.SizeOf<OpenFileName>(),
                Filter = filter,
                FilterIndex = 1,
                File = file,
                MaxFile = MaxPath,
                Title = title,
                Flags = FileMustExist | PathMustExist | NoChangeDirectory | Explorer,
            };

            var chosen = GetOpenFileName(ref dialog) != 0;
            return WindowsResult(chosen, chosen ? Marshal.PtrToStringUni(file) : null, chosen ? 0 : CommDlgExtendedError());
        }
        finally
        {
            Marshal.FreeHGlobal(file);
            Marshal.FreeHGlobal(title);
            Marshal.FreeHGlobal(filter);
        }
    }

    private static async Task<string?> ChooseOnLinuxAsync(CancellationToken cancellationToken)
    {
        // zenity (GNOME and most desktops) first, then kdialog (KDE). Each exits 0 with the path on its output, or 1 on cancel.
        string[] zenity = ["--file-selection", "--title=" + Title, "--file-filter=Token files | *.tokens.json *.json", "--file-filter=All files | *"];
        var chosen = await TryRunAsync("zenity", zenity, cancellationToken).ConfigureAwait(false);
        if (chosen.Started)
        {
            return chosen.Path;
        }

        chosen = await TryRunAsync("kdialog", ["--title", Title, "--getopenfilename", ".", "*.tokens.json *.json|Token files"], cancellationToken).ConfigureAwait(false);
        return chosen.Started
            ? chosen.Path
            : throw new PlatformNotSupportedException("No open file dialog: install zenity or kdialog, or start the editor with a token file path.");
    }

    private static async Task<string?> ChooseOnMacAsync(CancellationToken cancellationToken)
    {
        // Exits 0 with the POSIX path, or 1 when the user cancels (AppleScript error -128).
        var chosen = await TryRunAsync("osascript", ["-e", "POSIX path of (choose file with prompt \"" + Title + "\")"], cancellationToken).ConfigureAwait(false);
        return chosen.Started ? chosen.Path : throw new PlatformNotSupportedException("osascript is missing, so no open file dialog can be shown.");
    }

    /// <summary>
    /// A Windows dialog's answer: the chosen path, or <see langword="null"/> for a cancel. GetOpenFileName and
    /// GetSaveFileName return zero both for a cancel and for a failure, which only CommDlgExtendedError tells apart.
    /// </summary>
    internal static string? WindowsResult(bool chosen, string? path, int extendedError) =>
        chosen ? path
        : extendedError == 0 ? null
        : throw new Win32Exception(extendedError, "The file dialog failed (CommDlgExtendedError " + extendedError + ").");

    /// <summary>A dialog program's answer: exit code 0 with the path on its output, anything else a cancel.</summary>
    internal static string? ProgramResult(int exitCode, string output)
    {
        var path = output.TrimEnd('\r', '\n');
        return exitCode == 0 && path.Length > 0 ? path : null;
    }

    // Runs a dialog program. Not started means the program is not installed; a non-zero exit is a cancel.
    internal static async Task<(bool Started, string? Path)> TryRunAsync(string program, string[] arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception)
        {
            return (false, null);
        }

        if (process is null)
        {
            return (false, null);
        }

        using (process)
        {
            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return (true, ProgramResult(process.ExitCode, output));
        }
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", SetLastError = true)]
    private static extern int GetOpenFileName(ref OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    internal static extern int CommDlgExtendedError();

    // OPENFILENAMEW, which both dialogs take; every member blittable, so the call needs no runtime marshalling.
    [StructLayout(LayoutKind.Sequential)]
    internal struct OpenFileName
    {
        public int StructSize;
        public IntPtr Owner;
        public IntPtr Instance;
        public IntPtr Filter;
        public IntPtr CustomFilter;
        public int MaxCustomFilter;
        public int FilterIndex;
        public IntPtr File;
        public int MaxFile;
        public IntPtr FileTitle;
        public int MaxFileTitle;
        public IntPtr InitialDirectory;
        public IntPtr Title;
        public int Flags;
        public short FileOffset;
        public short FileExtension;
        public IntPtr DefaultExtension;
        public IntPtr CustomData;
        public IntPtr Hook;
        public IntPtr TemplateName;
        public IntPtr Reserved;
        public int ReservedFlags;
        public int FlagsEx;
    }
}

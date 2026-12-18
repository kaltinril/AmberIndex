namespace AmberIndex.Editor.Desktop;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;

/// <summary>
/// The desktop head: <c>AmberIndex.Editor.Desktop [file...] [--snapshot out.png [--theme light|dark] [--new] [--select path]
/// [--jump-error index] [--edit value] [--add-group name] [--add-token name [--type type] [--value json]
/// [--description text]] [--rename name] [--delete] [--save-as path] [--save]]</c>. Several files open as a stack of
/// layers, the first as the base and each later one on top.
/// </summary>
internal static class Program
{
    private const int SnapshotWidth = 1280;
    private const int SnapshotHeight = 800;

    [STAThread]
    public static int Main(string[] args)
    {
        var options = Options.Parse(args);
        return options.SnapshotPath is null ? RunWindow(options) : RunSnapshot(options);
    }

    private static AppBuilder Configure() => AppBuilder.Configure<App>().WithInterFont();

    private static int RunWindow(Options options) => Configure()
        .UsePlatformDetect()
        .StartWithClassicDesktopLifetime([], lifetime => lifetime.Startup += (_, _) =>
        {
            MainWindow? window = null;
            var settings = DesktopShell.LoadSettings();
            var files = new CommandLineFileAccess(
                options.Files,
                cancellationToken => StoragePickers.ChooseOpenPathAsync(window!, cancellationToken, settings.LastDirectory),
                (name, cancellationToken) => StoragePickers.ChooseSavePathAsync(window!, name, cancellationToken, settings.LastDirectory));
            var viewModel = new MainViewModel(files);
            window = new MainWindow { DataContext = viewModel };

            // Settings, theme, window placement and recent files; the snapshot mode below keeps none of them, so its frames
            // never depend on the machine.
            DesktopShell.Attach(window, files, viewModel, settings);

            // Files changed outside the editor (F19.7), looked at four times a second on the UI thread; a look with nothing
            // changed reads nothing, and one that fails is said in a toast instead of lost.
            var external = new ExternalFileWatcher(viewModel.Editor, viewModel.ApplyExternalChangeAsync);
            var looks = DispatcherTimer.Run(
                () =>
                {
                    _ = viewModel.LookForExternalChangesAsync(external.PollAsync);
                    return true;
                },
                TimeSpan.FromMilliseconds(250),
                DispatcherPriority.Background);
            window.Closed += (_, _) =>
            {
                looks.Dispose();
                external.Dispose();
            };

            if (files.HasStartupFile)
            {
                // async void: an event handler; OpenAsync and AddLayerAsync report every recoverable failure in the view
                // itself. A file that does not open stops the stack there: the layers after it would override a stack the
                // user did not ask for.
                window.Opened += async (_, _) =>
                {
                    if (await viewModel.OpenAsync())
                    {
                        while (files.HasStartupFile && await viewModel.AddLayerAsync())
                        {
                        }
                    }

                    files.ForgetStartupFiles();
                };
            }

            ((IClassicDesktopStyleApplicationLifetime)lifetime).MainWindow = window;
        });

    // Off-screen: Avalonia's headless platform drawn with Skia, so no display, window system or input is needed (CI runs
    // it on build agents with no display). The steps run through the view model's commands, then one frame is written.
    private static int RunSnapshot(Options options)
    {
        Configure()
            .UseSkia()
            .UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        // A snapshot never shows a dialog: the open picker is never asked (only the named files open), and save as writes
        // to the path it was given, or nowhere.
        var files = new CommandLineFileAccess(
            options.Files,
            _ => Task.FromResult<string?>(null),
            (_, _) => Task.FromResult(options.SaveAsPath));
        var viewModel = new MainViewModel(files);
        var window = new MainWindow { DataContext = viewModel, Width = SnapshotWidth, Height = SnapshotHeight };
        if (options.Theme is { } theme)
        {
            window.RequestedThemeVariant = theme;
        }

        window.Show();

        var script = options.Script();
        var exitCode = 1;
        using var stop = new CancellationTokenSource();
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                if (await script.RunAsync(viewModel))
                {
                    exitCode = WriteSnapshot(window, options.SnapshotPath!);
                }
                else
                {
                    Console.Error.WriteLine("No snapshot: " + viewModel.StatusText);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // What File.Create throws for a --snapshot path it cannot write (a missing folder, a read-only file, a
                // malformed or unsupported path).
                Console.Error.WriteLine("Could not write the snapshot to '" + options.SnapshotPath + "': " + exception.Message);
            }
            finally
            {
                stop.Cancel();
            }
        });
        Dispatcher.UIThread.MainLoop(stop.Token);
        window.Close();
        return exitCode;
    }

    private static int WriteSnapshot(Window window, string path)
    {
        Dispatcher.UIThread.RunJobs();
        using (var frame = window.CaptureRenderedFrame() ?? throw new IOException("The headless renderer produced no frame."))
        {
            frame.Save(path, PngBitmapEncoderOptions.Default);
        }

        // The cost of drawing this state (T04.4.2): each capture lays out and renders a whole frame.
        var milliseconds = new double[30];
        for (var i = 0; i < milliseconds.Length; i++)
        {
            var start = Stopwatch.GetTimestamp();
            window.InvalidateVisual();
            using var frame = window.CaptureRenderedFrame();
            milliseconds[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Array.Sort(milliseconds);
        Console.WriteLine(FormattableString.Invariant(
            $"Wrote {path}. Frame time over {milliseconds.Length} frames: median {milliseconds[milliseconds.Length / 2]:F2} ms, max {milliseconds[^1]:F2} ms"));
        return 0;
    }

    private sealed class Options
    {
        public List<string> Files { get; } = [];

        public string? SnapshotPath { get; private set; }

        public string? SaveAsPath { get; private set; }

        public ThemeVariant? Theme { get; private set; }

        private bool newFile;
        private string? select;
        private int? jumpToError;
        private string? edit;
        private string? addGroup;
        private string? addToken;
        private string? tokenType;
        private string? tokenValue;
        private string? tokenDescription;
        private string? rename;
        private bool delete;
        private bool save;

        public static Options Parse(string[] args)
        {
            var options = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--snapshot" when i + 1 < args.Length:
                        options.SnapshotPath = args[++i];
                        break;
                    case "--theme" when i + 1 < args.Length:
                        options.Theme = args[++i] switch
                        {
                            "dark" => ThemeVariant.Dark,
                            "light" => ThemeVariant.Light,
                            _ => null,
                        };
                        break;
                    case "--select" when i + 1 < args.Length:
                        options.select = args[++i];
                        break;
                    case "--jump-error" when i + 1 < args.Length && int.TryParse(args[i + 1], out var index):
                        options.jumpToError = index;
                        i++;
                        break;
                    case "--edit" when i + 1 < args.Length:
                        options.edit = args[++i];
                        break;
                    case "--save":
                        options.save = true;
                        break;
                    case "--new":
                        options.newFile = true;
                        break;
                    case "--save-as" when i + 1 < args.Length:
                        options.SaveAsPath = args[++i];
                        break;
                    case "--add-group" when i + 1 < args.Length:
                        options.addGroup = args[++i];
                        break;
                    case "--add-token" when i + 1 < args.Length:
                        options.addToken = args[++i];
                        break;
                    case "--type" when i + 1 < args.Length:
                        options.tokenType = args[++i];
                        break;
                    case "--value" when i + 1 < args.Length:
                        options.tokenValue = args[++i];
                        break;
                    case "--description" when i + 1 < args.Length:
                        options.tokenDescription = args[++i];
                        break;
                    case "--rename" when i + 1 < args.Length:
                        options.rename = args[++i];
                        break;
                    case "--delete":
                        options.delete = true;
                        break;
                    default:
                        options.Files.Add(args[i]);
                        break;
                }
            }

            return options;
        }

        // With no file named and no new file asked for, the snapshot shows the empty start; every file after the first is a
        // layer added on top.
        public SnapshotScript Script() => new()
        {
            New = newFile,
            Open = Files.Count > 0 && !newFile,
            AddLayers = newFile ? 0 : Math.Max(0, Files.Count - 1),
            Select = select,
            JumpToError = jumpToError,
            EditValue = edit,
            AddGroup = addGroup,
            AddToken = addToken,
            TokenType = tokenType,
            TokenValue = tokenValue,
            TokenDescription = tokenDescription,
            Rename = rename,
            Delete = delete,
            SaveAs = SaveAsPath is not null,
            Save = save,
        };
    }
}

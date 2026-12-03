using System;
using System.IO;
using System.Threading.Tasks;
using AmberIndex.Editor;
using AmberIndex.Editor.Desktop;

// AmberIndex.Editor.Desktop [file] [--snapshot out.png [--new] [--select path] [--jump-error index] [--edit value]
//   [--add-group name] [--add-token name [--type type] [--value json] [--description text]] [--rename name] [--delete]
//   [--save-as path] [--save]]
string? file = null;
string? snapshotPath = null;
string? select = null;
int? jumpToError = null;
string? edit = null;
var save = false;
var newFile = false;
string? saveAsPath = null;
string? addGroup = null;
string? addToken = null;
string? tokenType = null;
string? tokenValue = null;
string? tokenDescription = null;
string? rename = null;
var delete = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--snapshot" when i + 1 < args.Length:
            snapshotPath = args[++i];
            break;
        case "--select" when i + 1 < args.Length:
            select = args[++i];
            break;
        case "--jump-error" when i + 1 < args.Length && int.TryParse(args[i + 1], out var index):
            jumpToError = index;
            i++;
            break;
        case "--edit" when i + 1 < args.Length:
            edit = args[++i];
            break;
        case "--save":
            save = true;
            break;
        case "--new":
            newFile = true;
            break;
        case "--save-as" when i + 1 < args.Length:
            saveAsPath = args[++i];
            break;
        case "--add-group" when i + 1 < args.Length:
            addGroup = args[++i];
            break;
        case "--add-token" when i + 1 < args.Length:
            addToken = args[++i];
            break;
        case "--type" when i + 1 < args.Length:
            tokenType = args[++i];
            break;
        case "--value" when i + 1 < args.Length:
            tokenValue = args[++i];
            break;
        case "--description" when i + 1 < args.Length:
            tokenDescription = args[++i];
            break;
        case "--rename" when i + 1 < args.Length:
            rename = args[++i];
            break;
        case "--delete":
            delete = true;
            break;
        default:
            file ??= args[i];
            break;
    }
}

// A snapshot never shows a dialog: its save as writes to the path it was given.
var files = snapshotPath is not null && saveAsPath is not null
    ? new CommandLineFileAccess(file, NativeOpenDialog.ChooseAsync, (_, _) => Task.FromResult<string?>(saveAsPath))
    : new CommandLineFileAccess(file);
if (snapshotPath is null)
{
    using var game = new EditorGame(files, openAtStartup: files.HasStartupFile);
    game.Run();
    return 0;
}

// A snapshot never shows the window: RunOneFrame initializes and ticks the game without the loop that shows it.
using (var output = File.Create(snapshotPath))
{
    var snapshot = new EditorSnapshot(output)
    {
        New = newFile,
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
        SaveAs = saveAsPath is not null,
        Save = save,
    };
    using var game = new EditorGame(files, openAtStartup: files.HasStartupFile, snapshot);
    for (var frame = 0; frame < 600 && !game.SnapshotTaken; frame++)
    {
        game.RunOneFrame();
    }

    if (game.SnapshotTaken)
    {
        // Frame time with the snapshot's state on screen (T04.4.2), unthrottled so it measures the work, not the 60 Hz wait.
        game.IsFixedTimeStep = false;
        var frameMs = new double[120];
        var workMs = new double[frameMs.Length];
        for (var frame = 0; frame < frameMs.Length; frame++)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            game.RunOneFrame();
            frameMs[frame] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            workMs[frame] = game.LastFrameWork.TotalMilliseconds;
        }

        Report("Frame time", frameMs);
        Report("Update and Draw", workMs);
        return 0;
    }
}

Console.Error.WriteLine("No snapshot: the file did not open within 600 frames.");
return 1;

static void Report(string what, double[] milliseconds)
{
    Array.Sort(milliseconds);
    Console.WriteLine(FormattableString.Invariant(
        $"{what} over {milliseconds.Length} frames: median {milliseconds[milliseconds.Length / 2]:F2} ms, 95th percentile {milliseconds[(milliseconds.Length * 95) / 100]:F2} ms, max {milliseconds[^1]:F2} ms"));
}

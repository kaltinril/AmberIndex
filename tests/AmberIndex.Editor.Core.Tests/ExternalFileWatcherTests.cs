using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Desktop;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F19.7 on a real disk: the desktop head's watcher, through the library's <see cref="TokenFileWatcher"/>, hands the
/// editor a layer's file when it changes outside the editor, nothing for the editor's own save, and its absence when it
/// is deleted. Each test waits for the change it caused to reach the editor: it looks as the head's timer would, each time
/// the library's watcher flags a file, until the editor has been handed it or ten seconds pass.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ExternalFileWatcherTests : IDisposable
{
    private const string Game = "{ \"Enemy\": { \"$type\": \"number\", \"Speed\": { \"$value\": 120 } } }\n";

    private readonly string directory = Path.Combine(Path.GetTempPath(), "amberindex-watch-" + Guid.NewGuid().ToString("N"));
    private readonly List<(byte[]? Content, ExternalChange Outcome)> applied = [];

    // Every folder a watcher was made for, in order.
    private readonly List<string> watchedFolders = [];

    // Released each time a folder's watcher flags a file, on the watcher's thread. Never disposed: a late event of a
    // disposed watcher may still release it.
    private readonly SemaphoreSlim flags = new(0);

    public ExternalFileWatcherTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private async Task<(EditorViewModel Editor, ExternalFileWatcher Watcher, string Path)> OpenAsync()
    {
        var path = Path.Combine(directory, "game.tokens.json");
        await File.WriteAllTextAsync(path, Game, TestContext.Current.CancellationToken);
        var editor = new EditorViewModel(new FileSystemFileAccess(_ => Task.FromResult<string?>(path), (_, _) => Task.FromResult<string?>(null)));
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        var watcher = Watcher(editor);
        await watcher.PollAsync();
        // The first look compares the file as watching began with the editor's.
        var (first, outcome) = applied.ShouldHaveSingleItem();
        first.ShouldBe(Encoding.UTF8.GetBytes(Game));
        outcome.ShouldBe(ExternalChange.None);
        return (editor, watcher, path);
    }

    // The head's watcher, applying each change to the editor and recording it; a folder failing says what its watcher
    // throws instead of being watched.
    private ExternalFileWatcher Watcher(EditorViewModel editor, Func<string, Exception?>? failing = null) =>
        new(editor, async (layer, content) =>
        {
            var outcome = await editor.ApplyExternalChangeAsync(layer, content);
            applied.Add((content, outcome));
            return outcome;
        })
        {
            NewWatcher = (set, folder) =>
            {
                if (failing?.Invoke(folder) is { } failure)
                {
                    throw failure;
                }

                var watcher = ExternalFileWatcher.WatchFolder(set, folder);
                watchedFolders.Add(folder);
                watcher.Flagged += _ => flags.Release();
                return watcher;
            },
        };

    // Looks as the head's timer does, once now and again each time a watcher flags a file, until the editor has been
    // handed what the test waits for (after the first <paramref name="from"/> hand-overs), or ten seconds pass.
    private async Task<ExternalChange> AppliedAsync(ExternalFileWatcher watcher, Func<byte[]?, bool> content, int from = 0)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)
        {
            await watcher.PollAsync();
            foreach (var (seen, outcome) in applied.Skip(from))
            {
                if (content(seen))
                {
                    return outcome;
                }
            }

            try
            {
                await flags.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
            {
                throw new ShouldAssertException("The watcher handed the editor no such change within ten seconds.");
            }
        }
    }

    [Fact]
    public async Task A_file_written_outside_the_editor_reloads_its_layer_and_the_editor_s_own_save_does_not()
    {
        var (editor, watcher, path) = await OpenAsync();
        using var _ = watcher;
        editor.Select("Enemy.Speed");
        editor.EditValue("130").ShouldBeTrue();
        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        var saved = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(saved))).ShouldBe(ExternalChange.None);
        editor.CanUndo.ShouldBeTrue();

        var outside = Encoding.UTF8.GetBytes(Game.Replace("120", "175"));
        await File.WriteAllBytesAsync(path, outside, TestContext.Current.CancellationToken);

        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(outside))).ShouldBe(ExternalChange.Reloaded);
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(outside);
        editor.IsDirty.ShouldBeFalse();
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
    }

    [Fact]
    public async Task A_layer_added_later_from_another_folder_is_watched_too()
    {
        var path = Path.Combine(directory, "game.tokens.json");
        var more = Directory.CreateDirectory(Path.Combine(directory, "more")).FullName;
        var hard = Path.Combine(more, "hard.tokens.json");
        await File.WriteAllTextAsync(path, Game, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(hard, Game.Replace("120", "150"), TestContext.Current.CancellationToken);
        var paths = new Queue<string?>([path, hard]);
        var editor = new EditorViewModel(new FileSystemFileAccess(_ => Task.FromResult(paths.Dequeue()), (_, _) => Task.FromResult<string?>(null)));
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        using var watcher = Watcher(editor);
        await watcher.PollAsync();

        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        await watcher.PollAsync();
        var outside = Encoding.UTF8.GetBytes(Game.Replace("120", "190"));
        await File.WriteAllBytesAsync(hard, outside, TestContext.Current.CancellationToken);

        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(outside))).ShouldBe(ExternalChange.Reloaded);
        editor.Layers[1].Document.ToUtf8Bytes().ShouldBe(outside);
        editor.Layers[0].Document.ToUtf8Bytes().ShouldBe(Encoding.UTF8.GetBytes(Game));
    }

    [Fact]
    public async Task A_deleted_file_is_reported_and_saving_writes_it_back()
    {
        var (editor, watcher, path) = await OpenAsync();
        using var _ = watcher;

        File.Delete(path);

        (await AppliedAsync(watcher, content => content is null)).ShouldBe(ExternalChange.Missing);
        editor.IsDirty.ShouldBeTrue();

        (await editor.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ShouldBe(Game);
        editor.IsDirty.ShouldBeFalse();
    }

    // Two sibling folders, the first of which cannot be watched (removed between the check and the watch, say).
    [Fact]
    public async Task A_folder_that_cannot_be_watched_leaves_the_other_folders_watched()
    {
        var one = Directory.CreateDirectory(Path.Combine(directory, "one")).FullName;
        var two = Directory.CreateDirectory(Path.Combine(directory, "two")).FullName;
        var (editor, watcher, hard) = await TwoLayersAsync(one, two, folder => folder == one ? new ArgumentException("The directory name is invalid.") : null);
        using var _ = watcher;

        var outside = Encoding.UTF8.GetBytes(Game.Replace("120", "190"));
        await File.WriteAllBytesAsync(hard, outside, TestContext.Current.CancellationToken);

        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(outside))).ShouldBe(ExternalChange.Reloaded);
        editor.Layers[1].Document.ToUtf8Bytes().ShouldBe(outside);
    }

    // A reorder changes no file and no file's identity: nothing is read again, and the files stay watched.
    [Fact]
    public async Task Reordering_the_layers_reads_no_file_again_and_they_stay_watched()
    {
        var (editor, watcher, hard) = await TwoLayersAsync(directory, Directory.CreateDirectory(Path.Combine(directory, "more")).FullName);
        using var _ = watcher;
        var looks = applied.Count;

        editor.MoveLayer(editor.Layers[1], 0);
        await watcher.PollAsync();

        applied.Count.ShouldBe(looks);
        var outside = Encoding.UTF8.GetBytes(Game.Replace("120", "190"));
        await File.WriteAllBytesAsync(hard, outside, TestContext.Current.CancellationToken);
        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(outside))).ShouldBe(ExternalChange.Reloaded);
        editor.Layers[0].Document.ToUtf8Bytes().ShouldBe(outside);
    }

    // Another program's save caught midway: the cut-off file changes nothing and asks nothing, and each complete write after
    // it is handed over as a change, the bytes the file held before included.
    [Fact]
    public async Task A_half_written_file_changes_nothing_and_the_writes_after_it_are_applied()
    {
        var (editor, watcher, path) = await OpenAsync();
        using var _ = watcher;
        var original = Encoding.UTF8.GetBytes(Game);
        var half = original[..(original.Length / 2)];

        await File.WriteAllBytesAsync(path, half, TestContext.Current.CancellationToken);
        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(half))).ShouldBe(ExternalChange.None);
        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(original);
        editor.IsDirty.ShouldBeFalse();

        var looks = applied.Count;
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(original), looks)).ShouldBe(ExternalChange.None);

        var outside = Encoding.UTF8.GetBytes(Game.Replace("120", "175"));
        await File.WriteAllBytesAsync(path, outside, TestContext.Current.CancellationToken);
        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(outside))).ShouldBe(ExternalChange.Reloaded);
        editor.Document.ToUtf8Bytes().ShouldBe(outside);
    }

    // Opening a file watches its own folder alone, not every folder under it (a file in a home folder would otherwise use
    // up the system's file watches): a folder inside another's open file's folder gets a watcher of its own.
    [Fact]
    public async Task Each_open_file_s_folder_is_watched_on_its_own()
    {
        var more = Directory.CreateDirectory(Path.Combine(directory, "more")).FullName;
        var (editor, watcher, hard) = await TwoLayersAsync(directory, more);
        using var _ = watcher;

        watchedFolders.ShouldBe([directory, more]);
        var outside = Encoding.UTF8.GetBytes(Game.Replace("120", "190"));
        await File.WriteAllBytesAsync(hard, outside, TestContext.Current.CancellationToken);
        (await AppliedAsync(watcher, content => content is not null && content.SequenceEqual(outside))).ShouldBe(ExternalChange.Reloaded);
        editor.Layers[1].Document.ToUtf8Bytes().ShouldBe(outside);
    }

    // Opens game.tokens.json from the first folder and adds hard.tokens.json from the second as a layer, both watched once.
    private async Task<(EditorViewModel Editor, ExternalFileWatcher Watcher, string Hard)> TwoLayersAsync(string first, string second, Func<string, Exception?>? failing = null)
    {
        var path = Path.Combine(first, "game.tokens.json");
        var hard = Path.Combine(second, "hard.tokens.json");
        await File.WriteAllTextAsync(path, Game, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(hard, Game.Replace("120", "150"), TestContext.Current.CancellationToken);
        var paths = new Queue<string?>([path, hard]);
        var editor = new EditorViewModel(new FileSystemFileAccess(_ => Task.FromResult(paths.Dequeue()), (_, _) => Task.FromResult<string?>(null)));
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        var watcher = Watcher(editor, failing);
        await watcher.PollAsync();
        applied.Count.ShouldBe(2);
        return (editor, watcher, hard);
    }
}

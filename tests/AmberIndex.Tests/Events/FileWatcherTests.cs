using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// F07.6 <see cref="TokenFileWatcher"/> against a real directory (T07.6.1 to T07.6.3): a file change flags its layer, the
/// apply re-reads it on the test's thread, an editor's write-then-rename save is seen, and a locked file is retried. Each
/// test waits on the watcher's signal with a timeout; nothing sleeps.
/// </summary>
[Trait("Category", "Integration")]
public sealed class FileWatcherTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly string directory = Path.Combine(Path.GetTempPath(), "AmberIndex-watch-" + Guid.NewGuid().ToString("N"));

    public FileWatcherTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void A_changed_file_is_flagged_and_applied()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);
        var changes = 0;
        tokens.Changed += _ => changes++;

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}"""));
        tokens.ApplyPendingChanges();

        tokens.GetDouble("a").ShouldBe(2);
        changes.ShouldBe(1);
    }

    // Editors that save by writing a temporary file and renaming it over the original.
    [Fact]
    public void A_write_then_rename_save_is_seen()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);

        WaitForFlag(watcher, file, () =>
        {
            var temporary = Write("base.tokens.json.tmp", """{"$type": "number", "a": {"$value": 3}}""");
            File.Replace(temporary, file, null);
        });
        tokens.ApplyPendingChanges();

        tokens.GetDouble("a").ShouldBe(3);
    }

    // T07.6.3: a file another process holds open without sharing is ReadFailed; it is read again on the file's next change.
    [Fact]
    public void A_locked_file_is_retried()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.Skip("Only Windows enforces FileShare.None between processes; elsewhere file locks are advisory.");
        }

        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 4}}"""));
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            tokens.ApplyPendingChanges();
            tokens.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.ReadFailed]);
            tokens.GetDouble("a").ShouldBe(1);
        }

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 5}}"""));
        tokens.ApplyPendingChanges();

        tokens.Errors.ShouldBeEmpty();
        tokens.GetDouble("a").ShouldBe(5);
    }

    // S5: a file deleted and created again: the delete is a read failure, the new file is read.
    [Fact]
    public void A_deleted_and_recreated_file_is_read_again()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);

        WaitForFlag(watcher, file, () => File.Delete(file));
        tokens.ApplyPendingChanges();
        tokens.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.ReadFailed]);
        tokens.GetDouble("a").ShouldBe(1);

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}"""));
        tokens.ApplyPendingChanges();

        tokens.Errors.ShouldBeEmpty();
        tokens.GetDouble("a").ShouldBe(2);
    }

    // S5: a disposed watcher flags nothing more.
    [Fact]
    public void A_disposed_watcher_stops_flagging()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        var watcher = new TokenFileWatcher(tokens, directory);
        using var flagged = new ManualResetEventSlim();
        watcher.Flagged += _ => flagged.Set();

        watcher.Dispose();
        watcher.Dispose();
        File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}""");

        flagged.Wait(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken).ShouldBeFalse();
        tokens.ApplyPendingChanges();
        tokens.GetDouble("a").ShouldBe(1);
    }

    // Layers added after the watcher started are picked up by their SourcePath.
    [Fact]
    public void A_layer_added_later_is_picked_up()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var later = Write("hard.tokens.json", """{"a": {"$value": 5}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);
        tokens.AddLayer(TokenDocument.Load(File.ReadAllText(later), new TokenLoadOptions { SourcePath = later }));

        WaitForFlag(watcher, later, () => File.WriteAllText(later, """{"a": {"$value": 6}}"""));
        tokens.ApplyPendingChanges();

        tokens.GetDouble("a").ShouldBe(6);
    }

    // The draft, section 3, and T07.6.4: a watcher that could never fire throws, so a mistake fails at startup.
    [Fact]
    public void A_watcher_that_could_never_fire_throws()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load("{}"));

        Should.Throw<DirectoryNotFoundException>(() => new TokenFileWatcher(tokens, Path.Combine(directory, "missing")));
        Should.Throw<InvalidOperationException>(() => new TokenFileWatcher(tokens, directory));
        Should.Throw<ArgumentNullException>(() => new TokenFileWatcher(null!, directory));
        Should.Throw<ArgumentNullException>(() => new TokenFileWatcher(tokens, null!));
    }

    [Fact]
    public void LoadFile_records_the_full_path()
    {
        var file = Write("base.tokens.json", "{}");

        var document = TokenDocument.LoadFile(file);

        document.SourcePath.ShouldBe(Path.GetFullPath(file));
        document.Options.SourcePath.ShouldBe(Path.GetFullPath(file));
        Should.Throw<FileNotFoundException>(() => TokenDocument.LoadFile(Path.Combine(directory, "missing.json")));
    }

    private string Write(string name, string json)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, json);
        return path;
    }

    // Makes the change, then waits until the watcher has flagged the file's layer.
    private static void WaitForFlag(TokenFileWatcher watcher, string file, Action change)
    {
        using var flagged = new ManualResetEventSlim();
        void OnFlagged(string path)
        {
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
            {
                flagged.Set();
            }
        }

        watcher.Flagged += OnFlagged;
        try
        {
            change();
            flagged.Wait(Timeout).ShouldBeTrue("the watcher did not flag the change in time");
        }
        finally
        {
            watcher.Flagged -= OnFlagged;
        }
    }
}

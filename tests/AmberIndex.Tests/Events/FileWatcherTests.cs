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

    // macOS delivers the parent directory's events through FSEvents, with a latency and coalescing a delete and a create
    // of the same path, so watching a recreated directory again can take far longer there than seeing a file change; a
    // bound against a hang, not a timing.
    private static readonly TimeSpan RewatchTimeout = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? TimeSpan.FromSeconds(90) : Timeout;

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

    // Platform review S4: an unrelated layer whose SourcePath cannot be normalized neither stops the constructor nor the
    // watcher thread (Path.GetFullPath throws for it on net48 and on net10.0 alike for an embedded NUL).
    [Fact]
    public void A_layer_with_an_unusable_source_path_is_skipped()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        tokens.AddLayer(TokenDocument.Load("{}", new TokenLoadOptions { SourcePath = "bad\0path" }));
        using var watcher = new TokenFileWatcher(tokens, directory);

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}"""));
        tokens.ApplyPendingChanges();

        tokens.GetDouble("a").ShouldBe(2);
    }

    // Platform review S3: when the watcher reports an error (its buffer overflowed, so events were lost), every mapped
    // layer is flagged, so nothing is missed.
    [Fact]
    public void A_watcher_error_flags_every_mapped_layer()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);
        tokens.PendingCount.ShouldBe(0);

        watcher.FlagAll();

        tokens.PendingCount.ShouldBe(1);
    }

    // Platform review nit: a disposed watcher's sources leave the set.
    [Fact]
    public void Disposing_a_watcher_removes_its_sources()
    {
        var file = Write("base.tokens.json", "{}");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        var watcher = new TokenFileWatcher(tokens, directory);
        tokens.SourceCount.ShouldBe(1);

        watcher.Dispose();

        tokens.SourceCount.ShouldBe(0);
    }

    // Platform review nit: LoadFile shares the file as the watcher's opener does, so an editor holding it open for writing
    // does not stop the load.
    [Fact]
    public void LoadFile_reads_a_file_another_handle_holds_open_for_writing()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        using var editor = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        TokenDocument.LoadFile(file).Errors.ShouldBeEmpty();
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

    // T13.4.1: a file in the directory that no layer was loaded from is never flagged, so it is never read.
    [Fact]
    public void An_unmapped_file_in_the_directory_is_never_flagged_or_read()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);

        var other = Path.Combine(directory, "other.tokens.json");
        WaitForFlag(watcher, other, () => File.WriteAllText(other, """{"$type": "number", "a": {"$value": 9}}"""));

        tokens.PendingCount.ShouldBe(0);
        tokens.ApplyPendingChanges();
        tokens.GetDouble("a").ShouldBe(1);
    }

    // T13.4.1: a layer loaded from outside the directory is not watched, even from a sibling directory whose name starts
    // with the watched one's, or through a path that climbs out with "..".
    [Fact]
    public void A_layer_outside_the_directory_is_ignored()
    {
        var outside = directory + "-outside";
        Directory.CreateDirectory(outside);
        try
        {
            var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
            var sibling = Path.Combine(outside, "near.tokens.json");
            File.WriteAllText(sibling, """{"b": {"$type": "number", "$value": 2}}""");
            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(file));
            tokens.AddLayer(TokenDocument.LoadFile(sibling));
            tokens.AddLayer(TokenDocument.Load("{}", new TokenLoadOptions { SourcePath = Path.Combine(directory, "..", Path.GetFileName(outside), "near.tokens.json") }));
            using var watcher = new TokenFileWatcher(tokens, directory);

            tokens.SourceCount.ShouldBe(1);
            watcher.FlagAll();
            tokens.PendingCount.ShouldBe(1);
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    // T13.4.1: the watched directory deleted and created again (a checkout, a build step that clears a folder) is watched
    // again: the layers are flagged once it is back, so a file written before then is read, and later changes are seen.
    [Fact]
    public void A_deleted_and_recreated_directory_is_watched_again()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);
        using var rewatched = new ManualResetEventSlim();
        watcher.Rewatched += () => rewatched.Set();

        Directory.Delete(directory, recursive: true);
        Directory.CreateDirectory(directory);
        File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}""");
        rewatched.Wait(RewatchTimeout, TestContext.Current.CancellationToken).ShouldBeTrue("the watcher did not watch the recreated directory in time");
        tokens.ApplyPendingChanges();
        tokens.GetDouble("a").ShouldBe(2);

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 3}}"""));
        tokens.ApplyPendingChanges();

        tokens.GetDouble("a").ShouldBe(3);
    }

    // T13.4.1 (symlinks are not followed, accepted by default 2026-11-30): a layer whose file lies in a folder reached
    // through a link inside the directory is not watched, so the watcher never reads through a link. Windows without
    // developer mode cannot create a symbolic link, so there the folder link is a junction, which needs no privilege.
    [Fact]
    public void A_layer_in_a_linked_folder_is_not_watched()
    {
        var outside = directory + "-target";
        var link = Path.Combine(directory, "linked");
        Directory.CreateDirectory(outside);
        try
        {
            var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
            File.WriteAllText(Path.Combine(outside, "far.tokens.json"), """{"b": {"$type": "number", "$value": 2}}""");
            if (!TryLinkFolder(link, outside))
            {
                Assert.Skip("This machine can create neither a symbolic link nor a junction.");
            }

            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(file));
            tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(link, "far.tokens.json")));
            using var watcher = new TokenFileWatcher(tokens, directory);

            tokens.SourceCount.ShouldBe(1);
            watcher.FlagAll();
            tokens.PendingCount.ShouldBe(1);
        }
        finally
        {
            // The link first (deleting it leaves its target), so no dangling link is left for the directory's cleanup.
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            Directory.Delete(outside, recursive: true);
        }
    }

    // When every layer inside the directory is refused as reached through a link, the constructor says so, instead of
    // saying no layer was loaded from inside the directory.
    [Fact]
    public void A_set_whose_only_layers_are_behind_links_says_so()
    {
        var outside = directory + "-target";
        var link = Path.Combine(directory, "linked");
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllText(Path.Combine(outside, "far.tokens.json"), """{"b": {"$type": "number", "$value": 2}}""");
            if (!TryLinkFolder(link, outside))
            {
                Assert.Skip("This machine can create neither a symbolic link nor a junction.");
            }

            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(link, "far.tokens.json")));

            var message = Should.Throw<InvalidOperationException>(() => new TokenFileWatcher(tokens, directory)).Message;

            message.ShouldContain("through a link", Case.Sensitive);
            message.ShouldNotContain("was loaded from a file inside", Case.Sensitive);
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            Directory.Delete(outside, recursive: true);
        }
    }

    // T13.4.1: a layer loaded from a symbolic link to a file is not watched either.
    [Fact]
    public void A_layer_whose_file_is_a_symbolic_link_is_not_watched()
    {
#if NET
        var outside = directory + "-target";
        Directory.CreateDirectory(outside);
        try
        {
            var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
            var target = Path.Combine(outside, "far.tokens.json");
            File.WriteAllText(target, """{"b": {"$type": "number", "$value": 2}}""");
            var link = Path.Combine(directory, "link.tokens.json");
            try
            {
                File.CreateSymbolicLink(link, target);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
            {
                Assert.Skip("Creating a symbolic link needs a privilege this machine does not grant (Windows without developer mode).");
            }

            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(file));
            tokens.AddLayer(TokenDocument.LoadFile(link));
            using var watcher = new TokenFileWatcher(tokens, directory);

            tokens.SourceCount.ShouldBe(1);
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
#else
        Assert.Skip("File.CreateSymbolicLink does not exist on .NET Framework 4.8; the net10.0 run checks this.");
#endif
    }

    // T13.4.2 F1: the link check runs again when the file is opened, not only when its layer is flagged, so a folder swapped
    // for a link between the flag and ApplyPendingChanges is not read through; the layer keeps its content, in error.
    [Fact]
    public void A_folder_swapped_for_a_link_after_the_flag_is_not_read()
    {
        var sub = Path.Combine(directory, "sub");
        var outside = directory + "-target";
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(outside);
        try
        {
            var file = Path.Combine(sub, "base.tokens.json");
            File.WriteAllText(file, """{"$type": "number", "a": {"$value": 1}}""");
            File.WriteAllText(Path.Combine(outside, "base.tokens.json"), """{"$type": "number", "a": {"$value": 666}}""");
            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(file));
            using var watcher = new TokenFileWatcher(tokens, directory);
            watcher.FlagAll();

            Directory.Move(sub, Path.Combine(directory, "old"));
            if (!TryLinkFolder(sub, outside))
            {
                Assert.Skip("This machine can create neither a symbolic link nor a junction.");
            }

            tokens.ApplyPendingChanges();

            tokens.GetDouble("a").ShouldBe(1);
            tokens.Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.ReadFailed]);
        }
        finally
        {
            DeleteLink(sub);
            Directory.Delete(outside, recursive: true);
        }
    }

    // T13.4.2 F1: on Windows the opened handle's final path must lie inside the watched directory's, so a link that appears
    // between the check and the open is refused too; a watched directory that is itself reached through a link still works.
    [Fact]
    public void On_Windows_an_opened_file_must_resolve_inside_the_directory()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.Skip("The handle's final path is checked on Windows only.");
        }

        var outside = directory + "-target";
        var link = Path.Combine(directory, "linked");
        var alias = directory + "-alias";
        Directory.CreateDirectory(outside);
        try
        {
            var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
            File.WriteAllText(Path.Combine(outside, "far.tokens.json"), """{"b": {"$type": "number", "$value": 2}}""");
            if (!TryLinkFolder(link, outside) || !TryLinkFolder(alias, directory))
            {
                Assert.Skip("This machine can create neither a symbolic link nor a junction.");
            }

            Should.Throw<IOException>(() => TokenFileWatcher.OpenInside(Path.Combine(link, "far.tokens.json"), directory).Dispose());
            using var through = TokenFileWatcher.OpenInside(Path.Combine(alias, "base.tokens.json"), alias);
            through.ReadByte().ShouldBe('{');
            using var direct = TokenFileWatcher.OpenInside(file, directory);
            direct.ReadByte().ShouldBe('{');
        }
        finally
        {
            DeleteLink(link);
            DeleteLink(alias);
            Directory.Delete(outside, recursive: true);
        }
    }

    // T13.4.2 F2: a junction whose target cannot be read (a deny entry on the link itself) reports no link target, and is
    // still a link: the check fails closed.
    [Fact]
    public void A_junction_that_denies_reading_its_target_is_still_a_link()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.Skip("Junctions and icacls are Windows only.");
        }

        var outside = directory + "-target";
        var link = Path.Combine(directory, "linked");
        Directory.CreateDirectory(outside);
        var denied = false;
        try
        {
            File.WriteAllText(Path.Combine(outside, "far.tokens.json"), """{"b": {"$type": "number", "$value": 2}}""");
            if (!TryLinkFolder(link, outside))
            {
                Assert.Skip("This machine cannot create a junction.");
            }

            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(link, "far.tokens.json")));
            denied = Run("icacls", $"\"{link}\" /L /deny \"{Environment.UserName}:(F)\"");
            if (!denied)
            {
                Assert.Skip("icacls could not add a deny entry for the current user.");
            }

            Should.Throw<InvalidOperationException>(() => new TokenFileWatcher(tokens, directory).Dispose());
        }
        finally
        {
            if (denied)
            {
                Run("icacls", $"\"{link}\" /L /remove:d \"{Environment.UserName}\"");
            }

            DeleteLink(link);
            Directory.Delete(outside, recursive: true);
        }
    }

    // T13.4.2 F4: Path.GetFullPath leaves . and .. in a \\?\ path as they are, so a layer path that climbs out of the
    // directory with them is not inside it.
    [Fact]
    public void A_device_path_that_climbs_out_with_dot_dot_is_not_inside()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.Skip("Device paths are Windows only.");
        }

        var separator = Path.DirectorySeparatorChar;
        var device = $"{separator}{separator}?{separator}";
        var outside = directory + "-target";
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllText(Path.Combine(outside, "far.tokens.json"), """{"b": {"$type": "number", "$value": 2}}""");
            var tokens = new TokenSet();
            var source = device + Path.Combine(directory, "..", Path.GetFileName(outside), "far.tokens.json");
            tokens.AddLayer(TokenDocument.Load("""{"b": {"$type": "number", "$value": 2}}""", new TokenLoadOptions { SourcePath = source }));

            Should.Throw<InvalidOperationException>(() => new TokenFileWatcher(tokens, device + directory).Dispose());
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    // A watcher of the directory alone (a home or Downloads folder, where watching every subfolder can use up the system's
    // file watches): a layer in a subfolder is not watched, while the layer directly in the directory is.
    [Fact]
    public void Without_subdirectories_only_a_layer_directly_in_the_directory_is_watched()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var nested = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "sub")).FullName, "hard.tokens.json");
        File.WriteAllText(nested, """{"$type": "number", "b": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        tokens.AddLayer(TokenDocument.LoadFile(nested));
        using var watcher = new TokenFileWatcher(tokens, directory, includeSubdirectories: false);

        tokens.SourceCount.ShouldBe(1);
        File.WriteAllText(nested, """{"$type": "number", "b": {"$value": 2}}""");
        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}"""));
        tokens.PendingCount.ShouldBe(1);
        tokens.ApplyPendingChanges();
        tokens.GetDouble("a").ShouldBe(2);
        tokens.GetDouble("b").ShouldBe(1);

        watcher.FlagAll();
        tokens.PendingCount.ShouldBe(1);

        var onlyNested = new TokenSet();
        onlyNested.AddLayer(TokenDocument.LoadFile(nested));
        Should.Throw<InvalidOperationException>(() => new TokenFileWatcher(onlyNested, directory, includeSubdirectories: false));
    }

    // The default watches the subdirectories too.
    [Fact]
    public void By_default_a_layer_in_a_subdirectory_is_watched()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var nested = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "sub")).FullName, "hard.tokens.json");
        File.WriteAllText(nested, """{"$type": "number", "b": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        tokens.AddLayer(TokenDocument.LoadFile(nested));
        using var watcher = new TokenFileWatcher(tokens, directory);

        tokens.SourceCount.ShouldBe(2);
        WaitForFlag(watcher, nested, () => File.WriteAllText(nested, """{"$type": "number", "b": {"$value": 2}}"""));
        tokens.ApplyPendingChanges();

        tokens.GetDouble("b").ShouldBe(2);
    }

    // A system out of file watches (Linux's inotify limit) makes every new watcher report an error at once. The watcher
    // watches again after at most three errors in a row with no change to a layer seen between them, flagging every layer
    // each time, then keeps the watcher it has; a change seen makes the next error watch again.
    [Fact]
    public void Repeated_watcher_errors_watch_again_a_bounded_number_of_times()
    {
        var file = Write("base.tokens.json", """{"$type": "number", "a": {"$value": 1}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.LoadFile(file));
        using var watcher = new TokenFileWatcher(tokens, directory);
        var rewatches = 0;
        watcher.Rewatched += () => rewatches++;

        for (var i = 0; i < 10; i++)
        {
            watcher.RaiseError();
        }

        rewatches.ShouldBe(3);
        tokens.PendingCount.ShouldBe(1);
        tokens.ApplyPendingChanges();
        tokens.Errors.ShouldBeEmpty();

        WaitForFlag(watcher, file, () => File.WriteAllText(file, """{"$type": "number", "a": {"$value": 2}}"""));
        tokens.ApplyPendingChanges();
        tokens.GetDouble("a").ShouldBe(2);

        watcher.RaiseError();
        rewatches.ShouldBe(4);
    }

    // Deletes a folder link, never its target.
    private static void DeleteLink(string link)
    {
        if (Directory.Exists(link))
        {
            Directory.Delete(link);
        }
    }

    private static bool Run(string program, string arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    // A symbolic link to a folder, or on Windows without the privilege for one, a junction.
    private static bool TryLinkFolder(string link, string target)
    {
#if NET
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
        }
#endif
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return false;
        }

        using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        mklink.WaitForExit();
        return mklink.ExitCode == 0 && Directory.Exists(link);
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

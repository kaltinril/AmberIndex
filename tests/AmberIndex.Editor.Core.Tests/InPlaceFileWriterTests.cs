using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F04.7 (T04.7.2): saving writes the bytes into the original file, so everything else about the file (attributes, mode,
/// hard links, the symbolic link a shared token file is reached through) stays as it was.
/// </summary>
[Trait("Category", "Integration")]
public sealed class InPlaceFileWriterTests : IDisposable
{
    private static readonly byte[] Before = Encoding.UTF8.GetBytes("{\n  \"a\": { \"$type\": \"number\", \"$value\": 1 }\n}\n");
    private static readonly byte[] Longer = Encoding.UTF8.GetBytes("{\n  \"a\": { \"$type\": \"number\", \"$value\": 1234567 }\n}\n");
    private static readonly byte[] Shorter = Encoding.UTF8.GetBytes("{\n  \"a\": { \"$type\": \"number\", \"$value\": 2 }\n}\n");

    private readonly string directory = Path.Combine(Path.GetTempPath(), "amberindex-save-" + Guid.NewGuid().ToString("N"));

    public InPlaceFileWriterTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public void The_file_holds_exactly_the_new_bytes_and_no_other_file_is_left()
    {
        var path = Create("game.tokens.json", Before);

        InPlaceFileWriter.Write(path, Longer);
        File.ReadAllBytes(path).ShouldBe(Longer);

        InPlaceFileWriter.Write(path, Shorter);
        File.ReadAllBytes(path).ShouldBe(Shorter);
        Files().ShouldBe(["game.tokens.json"]);
    }

    [Fact]
    public void A_missing_file_is_not_created()
    {
        var path = Path.Combine(directory, "missing.tokens.json");

        Should.Throw<FileNotFoundException>(() => InPlaceFileWriter.Write(path, Before));

        Files().ShouldBeEmpty();
    }

    [Fact]
    public void Create_makes_a_new_file_holding_exactly_the_bytes_and_no_other_file()
    {
        var path = Path.Combine(directory, "new.tokens.json");

        InPlaceFileWriter.Create(path, Before);

        File.ReadAllBytes(path).ShouldBe(Before);
        Files().ShouldBe(["new.tokens.json"]);
    }

    [Fact]
    public void Create_refuses_an_existing_file_and_leaves_it_unchanged()
    {
        var path = Create("game.tokens.json", Before);

        Should.Throw<IOException>(() => InPlaceFileWriter.Create(path, Longer));

        File.ReadAllBytes(path).ShouldBe(Before);
        Files().ShouldBe(["game.tokens.json"]);
    }

    [Fact]
    public void A_read_only_file_is_refused_unchanged_and_no_stray_file_is_left()
    {
        var path = Create("game.tokens.json", Before);
        MakeReadOnly(path);
        if (CanOpenForWriting(path))
        {
            Assert.Skip("This account can write read-only files (for example root), so the refusal cannot be shown.");
        }

        var thrown = Should.Throw<Exception>(() => InPlaceFileWriter.Write(path, Longer));

        thrown.ShouldBeAssignableTo<UnauthorizedAccessException>();
        File.ReadAllBytes(path).ShouldBe(Before);
        Files().ShouldBe(["game.tokens.json"]);
    }

    // Only a write that began in the file is a PartlyWrittenException (the editor then asks about changes to the file instead
    // of reloading them); a file another program holds open is refused before writing, with no backup left.
    [Fact]
    public void Only_a_write_that_fails_part_way_is_a_PartlyWrittenException_naming_the_backup()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Windows enforces byte-range locks, which make a write fail after it began.");
            return;
        }

        var path = Create("game.tokens.json", Before);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Should.Throw<IOException>(() => InPlaceFileWriter.Write(path, Longer)).ShouldNotBeOfType<InPlaceFileWriter.PartlyWrittenException>();
        }

        Files().ShouldBe(["game.tokens.json"]);
        var large = Before.Concat(Enumerable.Repeat((byte)' ', 200_000)).ToArray();
        using (var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            // Far past the file's end, beyond what the backup's reads ask for, so only the large write meets the lock.
            holder.Lock(100_000, 100);
            var thrown = Should.Throw<InPlaceFileWriter.PartlyWrittenException>(() => InPlaceFileWriter.Write(path, large));
            var backup = Files().Where(name => name.EndsWith(".backup", StringComparison.Ordinal)).ShouldHaveSingleItem();
            thrown.Message.ShouldContain(backup, Case.Sensitive);
            holder.Unlock(100_000, 100);
            File.ReadAllBytes(Path.Combine(directory, backup)).ShouldBe(Before);
        }
    }

    [Fact]
    public void The_file_keeps_its_attributes_or_mode()
    {
        var path = Create("game.tokens.json", Before);
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        InPlaceFileWriter.Write(path, Longer);

        File.ReadAllBytes(path).ShouldBe(Longer);
        if (OperatingSystem.IsWindows())
        {
            File.GetAttributes(path).HasFlag(FileAttributes.Hidden).ShouldBeTrue();
        }
        else
        {
            File.GetUnixFileMode(path).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public void A_hard_link_to_the_file_sees_the_new_bytes()
    {
        var path = Create("game.tokens.json", Before);
        var link = Path.Combine(directory, "linked.tokens.json");
        if (!HardLink.TryCreate(link, path))
        {
            Assert.Skip("This file system cannot create a hard link here.");
        }

        InPlaceFileWriter.Write(path, Longer);

        File.ReadAllBytes(link).ShouldBe(Longer);
    }

    [Fact]
    public void Saving_through_a_symbolic_link_updates_its_target_and_keeps_the_link()
    {
        var target = Create("shared.tokens.json", Before);
        var link = Path.Combine(directory, "game.tokens.json");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links (on Windows, Developer Mode or elevation is needed): " + exception.Message);
        }

        InPlaceFileWriter.Write(link, Longer);

        File.ReadAllBytes(target).ShouldBe(Longer);
        new FileInfo(link).LinkTarget.ShouldBe(target);
        Files().ShouldBe(["game.tokens.json", "shared.tokens.json"], ignoreOrder: true);
    }

    [Fact]
    public void The_backup_holds_the_original_bytes_and_is_no_more_open_than_the_original()
    {
        var path = Create("game.tokens.json", Before);
        if (OperatingSystem.IsWindows())
        {
            // A protected rule set wider folders cannot widen: only the current user.
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, AccessControlType.Allow));
            new FileInfo(path).SetAccessControl(security);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var backup = InPlaceFileWriter.CreateBackup(path);

        File.ReadAllBytes(backup).ShouldBe(Before);
        if (OperatingSystem.IsWindows())
        {
            var copied = new FileInfo(backup).GetAccessControl(AccessControlSections.Access);
            copied.AreAccessRulesProtected.ShouldBeTrue();
            Describe(copied).ShouldBe(Describe(new FileInfo(path).GetAccessControl(AccessControlSections.Access)));
        }
        else
        {
            File.GetUnixFileMode(backup).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public void The_backup_is_hidden()
    {
        var path = Create("game.tokens.json", Before);

        var backup = InPlaceFileWriter.CreateBackup(path);

        Path.GetFileName(backup).ShouldStartWith(".", Case.Sensitive);
        if (OperatingSystem.IsWindows())
        {
            File.GetAttributes(backup).HasFlag(FileAttributes.Hidden).ShouldBeTrue();
        }
    }

    [SupportedOSPlatform("windows")]
    private static string[] Describe(FileSecurity security) =>
        security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => $"{rule.IdentityReference.Value} {rule.AccessControlType} {rule.FileSystemRights} {rule.IsInherited}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private string Create(string name, byte[] content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private string[] Files() => Directory.EnumerateFiles(directory).Select(Path.GetFileName).Select(name => name!).ToArray();

    private static void MakeReadOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    private static bool CanOpenForWriting(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static class HardLink
    {
        public static bool TryCreate(string link, string existing) =>
            OperatingSystem.IsWindows() ? CreateHardLink(link, existing, IntPtr.Zero) : Link(existing, link) == 0;

        [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLink(string link, string existing, IntPtr securityAttributes);

        [DllImport("libc", EntryPoint = "link", SetLastError = true)]
        private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existing, [MarshalAs(UnmanagedType.LPUTF8Str)] string link);
    }
}

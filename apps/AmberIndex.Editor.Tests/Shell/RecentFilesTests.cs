using System;
using System.Linq;
using AmberIndex.Editor.Shell;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The recent files list: most recent first, no duplicates, at most ten, missing files dropped.</summary>
public sealed class RecentFilesTests
{
    [Fact]
    public void The_most_recent_file_comes_first()
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);

        recent.Add("/a.tokens.json");
        recent.Add("/b.tokens.json");
        recent.Add("/c.tokens.json");

        recent.Paths.ShouldBe(["/c.tokens.json", "/b.tokens.json", "/a.tokens.json"]);
    }

    [Fact]
    public void Opening_a_listed_file_again_moves_it_to_the_top_without_a_duplicate()
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);
        recent.Add("/a.tokens.json");
        recent.Add("/b.tokens.json");

        recent.Add("/a.tokens.json");

        recent.Paths.ShouldBe(["/a.tokens.json", "/b.tokens.json"]);
    }

    [Fact]
    public void Paths_differing_only_in_case_are_one_file_where_the_comparer_ignores_case()
    {
        var windows = new RecentFiles(new InMemorySettingsStore(), StringComparer.OrdinalIgnoreCase);
        windows.Add(@"C:\Games\A.tokens.json");
        windows.Add(@"c:\games\a.TOKENS.json");
        windows.Paths.ShouldBe([@"c:\games\a.TOKENS.json"]);

        var linux = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);
        linux.Add("/games/A.tokens.json");
        linux.Add("/games/a.tokens.json");
        linux.Paths.Count.ShouldBe(2);
    }

    [Fact]
    public void The_list_keeps_at_most_ten_files()
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);

        for (var i = 0; i < 14; i++)
        {
            recent.Add("/f" + i + ".json");
        }

        recent.Paths.Count.ShouldBe(10);
        recent.Paths[0].ShouldBe("/f13.json");
        recent.Paths[^1].ShouldBe("/f4.json");
    }

    [Fact]
    public void Files_that_no_longer_exist_are_dropped_when_the_list_is_shown()
    {
        var store = new InMemorySettingsStore();
        var recent = new RecentFiles(store, StringComparer.Ordinal);
        recent.Add("/gone.json");
        recent.Add("/here/kept.tokens.json");

        var shown = recent.Visible(path => path != "/gone.json");

        shown.Select(f => f.Path).ShouldBe(["/here/kept.tokens.json"]);
        shown[0].Name.ShouldBe("kept.tokens.json");
        shown[0].Folder.ShouldBe(System.IO.Path.GetDirectoryName("/here/kept.tokens.json"));
        recent.Paths.ShouldBe(["/here/kept.tokens.json"]);
        new RecentFiles(store, StringComparer.Ordinal).Paths.ShouldBe(["/here/kept.tokens.json"]);
    }

    [Fact]
    public void A_file_can_be_removed_from_the_list_and_the_change_is_announced()
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.OrdinalIgnoreCase);
        recent.Add("/A.json");
        recent.Add("/b.json");
        var changes = 0;
        recent.Changed += (_, _) => changes++;

        recent.Remove("/a.json");

        recent.Paths.ShouldBe(["/b.json"]);
        changes.ShouldBe(1);

        recent.Remove("/not-listed.json");
        changes.ShouldBe(1);

        recent.Clear();
        recent.Paths.ShouldBeEmpty();
        changes.ShouldBe(2);
    }

    [Fact]
    public void Blank_paths_are_ignored()
    {
        var recent = new RecentFiles(new InMemorySettingsStore(), StringComparer.Ordinal);

        recent.Add("   ");

        recent.Paths.ShouldBeEmpty();
    }

    [Fact]
    public void A_damaged_stored_list_reads_as_empty()
    {
        var store = new InMemorySettingsStore();
        store.Set("recentFiles", "[\"/a.json\", 3, null");

        new RecentFiles(store, StringComparer.Ordinal).Paths.ShouldBeEmpty();
    }
}

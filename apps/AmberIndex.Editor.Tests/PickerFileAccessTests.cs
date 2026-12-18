using System;
using System.IO;
using AmberIndex.Editor.Core;
using System.Text;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The browser head's file access decisions (<see cref="PickerFileAccess"/>): a save writes back through the handle of
/// the file it is for when the browser gave one, and otherwise downloads the editor's exact bytes under the file's name.
/// </summary>
public sealed class PickerFileAccessTests
{
    // A byte order mark, CRLF line endings and a non-ASCII character: a download must keep every byte.
    private static readonly byte[] Original = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("{\r\n  \"Größe\": {}\r\n}\r\n")];
    private static readonly byte[] Edited = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("{\r\n  \"Größe\": { \"$value\": 1 }\r\n}\r\n")];

    private static System.Threading.CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_returns_the_picked_file_name_and_exact_bytes()
    {
        var access = new PickerFileAccess(new FakeFilePicker().Opens("game.tokens.json", Original));

        var opened = (await access.OpenAsync(Cancel)).ShouldNotBeNull();

        opened.Name.ShouldBe("game.tokens.json");
        opened.Content.ToArray().ShouldBe(Original);
    }

    [Fact]
    public async Task A_dropped_file_opens_without_the_picker_and_saves_by_download()
    {
        var picker = new FakeFilePicker();
        var access = new PickerFileAccess(picker);
        OpenedFile? opened = null;

        var result = await access.OpenDroppedAsync(new PickedFile("dropped.tokens.json", Original, null), async () =>
        {
            opened = await access.OpenAsync(Cancel);
            return opened is not null;
        });

        result.ShouldBeTrue();
        opened.ShouldNotBeNull().Name.ShouldBe("dropped.tokens.json");
        opened.Content.ToArray().ShouldBe(Original);
        (await access.SaveAsync(opened.File, "dropped.tokens.json", Edited, Cancel)).ShouldBeTrue();
        picker.Downloads.ShouldHaveSingleItem().Content.ShouldBe(Edited);
    }

    [Fact]
    public async Task A_dropped_file_that_the_open_never_asked_for_is_forgotten()
    {
        var picker = new FakeFilePicker().OpenCancelled();
        var access = new PickerFileAccess(picker);

        (await access.OpenDroppedAsync(new PickedFile("dropped.tokens.json", Original, null), () => Task.FromResult(false))).ShouldBeFalse();

        (await access.OpenAsync(Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Save_after_opening_a_writable_file_writes_it_in_place_and_downloads_nothing()
    {
        var file = new FakeWritableFile("game.tokens.json");
        var picker = new FakeFilePicker().Opens("game.tokens.json", Original, file);
        var access = new PickerFileAccess(picker);
        var opened = (await access.OpenAsync(Cancel)).ShouldNotBeNull();

        (await access.SaveAsync(opened.File, "game.tokens.json", Edited, Cancel)).ShouldBeTrue();

        file.Writes.ShouldHaveSingleItem().ShouldBe(Edited);
        picker.Downloads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_after_opening_a_file_the_browser_cannot_write_downloads_the_exact_bytes_under_its_name()
    {
        var picker = new FakeFilePicker().Opens("game.tokens.json", Original);
        var access = new PickerFileAccess(picker);
        var opened = (await access.OpenAsync(Cancel)).ShouldNotBeNull();

        opened.File.ShouldBeNull();
        (await access.SaveAsync(opened.File, "game.tokens.json", Edited, Cancel)).ShouldBeTrue();

        var download = picker.Downloads.ShouldHaveSingleItem();
        download.Name.ShouldBe("game.tokens.json");
        download.Content.ShouldBe(Edited);
    }

    [Fact]
    public async Task Save_as_with_a_save_picker_writes_the_chosen_file_and_later_saves_write_there()
    {
        var chosen = new FakeWritableFile("renamed.tokens.json");
        var picker = new FakeFilePicker { CanChooseSaveTarget = true }.ChoosesSaveTarget(chosen);
        var access = new PickerFileAccess(picker);

        var saved = (await access.SaveAsAsync("untitled.tokens.json", Original, [], Cancel)).ShouldNotBeNull();
        saved.Name.ShouldBe("renamed.tokens.json");
        (await access.SaveAsync(saved.File, saved.Name, Edited, Cancel)).ShouldBeTrue();

        picker.SuggestedNames.ShouldHaveSingleItem().ShouldBe("untitled.tokens.json");
        chosen.Writes.Count.ShouldBe(2);
        chosen.Writes[0].ShouldBe(Original);
        chosen.Writes[1].ShouldBe(Edited);
        picker.Downloads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_as_without_a_save_picker_downloads_under_the_suggested_name_and_later_saves_download_too()
    {
        // The opened file was writable, but a save as that downloads makes the download the open file, so a later save
        // must not write the new content into the first file.
        var first = new FakeWritableFile("game.tokens.json");
        var picker = new FakeFilePicker().Opens("game.tokens.json", Original, first);
        var access = new PickerFileAccess(picker);
        await access.OpenAsync(Cancel);

        var saved = (await access.SaveAsAsync("game.tokens.json", Original, [], Cancel)).ShouldNotBeNull();
        saved.Name.ShouldBe("game.tokens.json");
        saved.File.ShouldBeNull();
        (await access.SaveAsync(saved.File, saved.Name, Edited, Cancel)).ShouldBeTrue();

        first.Writes.ShouldBeEmpty();
        picker.SuggestedNames.ShouldBeEmpty();
        picker.Downloads.Count.ShouldBe(2);
        picker.Downloads[0].Name.ShouldBe("game.tokens.json");
        picker.Downloads[0].Content.ShouldBe(Original);
        picker.Downloads[1].Name.ShouldBe("game.tokens.json");
        picker.Downloads[1].Content.ShouldBe(Edited);
    }

    [Fact]
    public async Task A_cancelled_save_as_writes_nothing()
    {
        var opened = new FakeWritableFile("game.tokens.json");
        var picker = new FakeFilePicker { CanChooseSaveTarget = true }.Opens("game.tokens.json", Original, opened).ChoosesSaveTarget(null);
        var access = new PickerFileAccess(picker);
        await access.OpenAsync(Cancel);

        (await access.SaveAsAsync("game.tokens.json", Edited, [], Cancel)).ShouldBeNull();

        opened.Writes.ShouldBeEmpty();
        picker.Downloads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_save_as_write_throws()
    {
        var chosen = new FakeWritableFile("other.tokens.json") { WriteFailure = new IOException("The disk is full.") };
        var picker = new FakeFilePicker { CanChooseSaveTarget = true }.ChoosesSaveTarget(chosen);

        await Should.ThrowAsync<IOException>(() => new PickerFileAccess(picker).SaveAsAsync("game.tokens.json", Edited, [], Cancel));
    }

    // A stack: each layer saves through its own handle, or downloads when it has none.
    [Fact]
    public async Task Each_opened_file_saves_through_its_own_handle_or_downloads()
    {
        var first = new FakeWritableFile("base.tokens.json");
        var second = new FakeWritableFile("hard.tokens.json");
        var picker = new FakeFilePicker().Opens("base.tokens.json", Original, first).Opens("hard.tokens.json", Original, second).Opens("plain.tokens.json", Original);
        var access = new PickerFileAccess(picker);
        var baseFile = (await access.OpenAsync(Cancel)).ShouldNotBeNull();
        var hardFile = (await access.OpenAsync(Cancel)).ShouldNotBeNull();
        var plainFile = (await access.OpenAsync(Cancel)).ShouldNotBeNull();

        await access.SaveAsync(baseFile.File, baseFile.Name, Edited, Cancel);
        await access.SaveAsync(plainFile.File, plainFile.Name, Edited, Cancel);

        first.Writes.ShouldHaveSingleItem().ShouldBe(Edited);
        second.Writes.ShouldBeEmpty();
        picker.Downloads.ShouldHaveSingleItem().Name.ShouldBe("plain.tokens.json");
        hardFile.File.ShouldBeSameAs(second);
    }

    [Fact]
    public void The_picker_is_required() =>
        Should.Throw<ArgumentNullException>(() => new PickerFileAccess(null!));
}

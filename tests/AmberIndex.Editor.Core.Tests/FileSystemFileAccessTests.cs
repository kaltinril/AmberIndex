using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// T04.3.2: file access for heads with a file system. The head chooses a path (an open dialog, the command line), the
/// chosen file is read, and a save writes back into the file last opened.
/// </summary>
[Trait("Category", "Integration")]
public sealed class FileSystemFileAccessTests : IDisposable
{
    private static readonly byte[] Game = Encoding.UTF8.GetBytes("{ \"a\": { \"$type\": \"number\", \"$value\": 1 } }\n");
    private static readonly byte[] Edited = Encoding.UTF8.GetBytes("{ \"a\": { \"$type\": \"number\", \"$value\": 2 } }\n");

    private readonly string directory = Path.Combine(Path.GetTempPath(), "amberindex-access-" + Guid.NewGuid().ToString("N"));
    private readonly Queue<string?> choices = new();
    private readonly Queue<string?> saveChoices = new();
    private readonly List<string> suggested = [];

    public FileSystemFileAccessTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task Opening_reads_the_chosen_file_and_names_it()
    {
        var path = Create("game.tokens.json", Game);
        choices.Enqueue(path);

        var file = (await Access().OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull();

        file.Name.ShouldBe("game.tokens.json");
        file.Content.ToArray().ShouldBe(Game);
    }

    [Fact]
    public async Task A_cancelled_choice_opens_nothing()
    {
        choices.Enqueue(null);

        (await Access().OpenAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Saving_writes_into_the_file_last_opened()
    {
        var first = Create("first.tokens.json", Game);
        var second = Create("second.tokens.json", Game);
        choices.Enqueue(first);
        choices.Enqueue(second);
        choices.Enqueue(null);
        var access = Access();
        await access.OpenAsync(TestContext.Current.CancellationToken);
        await access.OpenAsync(TestContext.Current.CancellationToken);
        await access.OpenAsync(TestContext.Current.CancellationToken);

        (await access.SaveAsync("second.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();

        File.ReadAllBytes(second).ShouldBe(Edited);
        File.ReadAllBytes(first).ShouldBe(Game);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ShouldBe(["first.tokens.json", "second.tokens.json"]);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_throws_and_saving_still_goes_to_the_file_opened_before()
    {
        var first = Create("first.tokens.json", Game);
        choices.Enqueue(first);
        choices.Enqueue(Path.Combine(directory, "missing.tokens.json"));
        var access = Access();
        await access.OpenAsync(TestContext.Current.CancellationToken);

        await Should.ThrowAsync<FileNotFoundException>(() => access.OpenAsync(TestContext.Current.CancellationToken));
        (await access.SaveAsync("first.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();

        File.ReadAllBytes(first).ShouldBe(Edited);
    }

    [Fact]
    public async Task Saving_before_anything_was_opened_writes_nothing()
    {
        (await Access().SaveAsync("game.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeFalse();

        Directory.EnumerateFiles(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_as_creates_the_chosen_file_and_later_saves_write_into_it()
    {
        var path = Path.Combine(directory, "new.tokens.json");
        saveChoices.Enqueue(path);
        var access = Access();

        (await access.SaveAsAsync("untitled.tokens.json", Game, TestContext.Current.CancellationToken)).ShouldBe("new.tokens.json");
        File.ReadAllBytes(path).ShouldBe(Game);
        suggested.ShouldBe(["untitled.tokens.json"]);

        (await access.SaveAsync("new.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();
        File.ReadAllBytes(path).ShouldBe(Edited);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).ShouldBe(["new.tokens.json"]);
    }

    [Fact]
    public async Task Save_as_over_an_existing_file_writes_into_it_and_leaves_no_other_file()
    {
        var opened = Create("game.tokens.json", Game);
        var target = Create("other.tokens.json", Game);
        choices.Enqueue(opened);
        saveChoices.Enqueue(target);
        var access = Access();
        await access.OpenAsync(TestContext.Current.CancellationToken);

        (await access.SaveAsAsync("game.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBe("other.tokens.json");

        File.ReadAllBytes(target).ShouldBe(Edited);
        File.ReadAllBytes(opened).ShouldBe(Game);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ShouldBe(["game.tokens.json", "other.tokens.json"]);
    }

    [Fact]
    public async Task A_cancelled_save_as_writes_nothing_and_saving_still_goes_to_the_file_opened_before()
    {
        var opened = Create("game.tokens.json", Game);
        choices.Enqueue(opened);
        saveChoices.Enqueue(null);
        var access = Access();
        await access.OpenAsync(TestContext.Current.CancellationToken);

        (await access.SaveAsAsync("game.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeNull();
        File.ReadAllBytes(opened).ShouldBe(Game);

        (await access.SaveAsync("game.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();
        File.ReadAllBytes(opened).ShouldBe(Edited);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).ShouldBe(["game.tokens.json"]);
    }

    private FileSystemFileAccess Access() => new(
        _ => Task.FromResult(choices.Dequeue()),
        (name, _) =>
        {
            suggested.Add(name);
            return Task.FromResult(saveChoices.Dequeue());
        });

    private string Create(string name, byte[] content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, content);
        return path;
    }
}

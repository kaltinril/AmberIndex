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
/// chosen file is read, and a save writes back into the file it names.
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
    public async Task Saving_writes_into_the_file_it_names_whichever_was_opened_last()
    {
        var first = Create("first.tokens.json", Game);
        var second = Create("second.tokens.json", Game);
        choices.Enqueue(first);
        choices.Enqueue(second);
        var access = Access();
        var firstFile = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File;
        var secondFile = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File;

        (await access.SaveAsync(firstFile, "first.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();

        File.ReadAllBytes(first).ShouldBe(Edited);
        File.ReadAllBytes(second).ShouldBe(Game);
        secondFile.ShouldNotBe(firstFile);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ShouldBe(["first.tokens.json", "second.tokens.json"]);
    }

    [Fact]
    public async Task Saving_a_file_deleted_since_it_was_opened_writes_it_again()
    {
        var path = Create("game.tokens.json", Game);
        choices.Enqueue(path);
        var access = Access();
        var file = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File;
        File.Delete(path);

        (await access.SaveAsync(file, "game.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();

        File.ReadAllBytes(path).ShouldBe(Edited);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).ShouldBe(["game.tokens.json"]);
    }

    [Fact]
    public async Task The_same_file_opened_twice_is_one_file_and_another_name_is_another()
    {
        var path = Create("game.tokens.json", Game);
        Create("other.tokens.json", Game);
        choices.Enqueue(path);
        choices.Enqueue(Path.Combine(directory, ".", "game.tokens.json"));
        choices.Enqueue(Path.Combine(directory, "other.tokens.json"));
        var access = Access();

        var first = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File;
        var again = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File;
        var other = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File;

        again.ShouldBe(first);
        again.ShouldNotBeNull().GetHashCode().ShouldBe(first.ShouldNotBeNull().GetHashCode());
        other.ShouldNotBe(first);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_throws()
    {
        choices.Enqueue(Path.Combine(directory, "missing.tokens.json"));

        await Should.ThrowAsync<FileNotFoundException>(() => Access().OpenAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Saving_a_file_the_head_did_not_give_writes_nothing()
    {
        (await Access().SaveAsync(null, "game.tokens.json", Edited, TestContext.Current.CancellationToken)).ShouldBeFalse();

        Directory.EnumerateFiles(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_as_creates_the_chosen_file_and_later_saves_write_into_it()
    {
        var path = Path.Combine(directory, "new.tokens.json");
        saveChoices.Enqueue(path);
        var access = Access();

        var saved = (await access.SaveAsAsync("untitled.tokens.json", Game, [], TestContext.Current.CancellationToken)).ShouldNotBeNull();
        saved.Name.ShouldBe("new.tokens.json");
        File.ReadAllBytes(path).ShouldBe(Game);
        suggested.ShouldBe(["untitled.tokens.json"]);

        (await access.SaveAsync(saved.File, saved.Name, Edited, TestContext.Current.CancellationToken)).ShouldBeTrue();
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

        (await access.SaveAsAsync("game.tokens.json", Edited, [], TestContext.Current.CancellationToken)).ShouldNotBeNull().Name.ShouldBe("other.tokens.json");

        File.ReadAllBytes(target).ShouldBe(Edited);
        File.ReadAllBytes(opened).ShouldBe(Game);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ShouldBe(["game.tokens.json", "other.tokens.json"]);
    }

    [Fact]
    public async Task A_cancelled_save_as_writes_nothing()
    {
        var opened = Create("game.tokens.json", Game);
        saveChoices.Enqueue(null);

        (await Access().SaveAsAsync("game.tokens.json", Edited, [], TestContext.Current.CancellationToken)).ShouldBeNull();

        File.ReadAllBytes(opened).ShouldBe(Game);
        Directory.EnumerateFiles(directory).Select(Path.GetFileName).ShouldBe(["game.tokens.json"]);
    }

    [Fact]
    public async Task Save_as_into_a_file_open_as_another_layer_is_refused_before_writing()
    {
        var other = Create("base.tokens.json", Game);
        choices.Enqueue(other);
        saveChoices.Enqueue(Path.Combine(directory, "BASE.tokens.json"));
        saveChoices.Enqueue(Path.Combine(directory, "fresh.tokens.json"));
        var access = Access();
        var open = (await access.OpenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().File.ShouldNotBeNull();

        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            var refusal = await Should.ThrowAsync<IOException>(() => access.SaveAsAsync("hard.tokens.json", Edited, [open], TestContext.Current.CancellationToken));
            refusal.Message.ShouldContain("BASE.tokens.json", Case.Sensitive);
            File.ReadAllBytes(other).ShouldBe(Game);
        }
        else
        {
            saveChoices.Dequeue();
        }

        (await access.SaveAsAsync("hard.tokens.json", Edited, [open], TestContext.Current.CancellationToken)).ShouldNotBeNull().Name.ShouldBe("fresh.tokens.json");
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

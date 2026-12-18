using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F04.3: opening a token file through <see cref="IFileAccess"/>; content problems never fail the open.</summary>
public sealed class OpenFileTests
{
    private const string Valid = "{\n  \"Enemy\": {\n    \"Speed\": { \"$type\": \"number\", \"$value\": 120 }\n  }\n}\n";
    private const string Truncated = "{\n  \"Enemy\": {\n    \"Speed\": { \"$type\": \"number\", \"$value\": 120 }\n";
    private const string WithNoteMember = "{\n  \"Speed\": { \"$type\": \"number\", \"$value\": 120, \"comment\": \"tuned\" }\n}\n";

    [Fact]
    public async Task Opening_a_file_exposes_its_name_and_document_with_no_errors()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", Valid));

        var opened = await editor.OpenAsync(TestContext.Current.CancellationToken);

        opened.ShouldBeTrue();
        editor.FileName.ShouldBe("game.tokens.json");
        editor.Document.ShouldNotBeNull();
        editor.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Opening_a_file_raises_PropertyChanged_for_the_name_document_errors_and_tree()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", Valid));
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await editor.OpenAsync(TestContext.Current.CancellationToken);

        changed.ShouldBe(
            [
                nameof(EditorViewModel.Layers), nameof(EditorViewModel.ActiveLayer), nameof(EditorViewModel.FileName),
                nameof(EditorViewModel.Document), nameof(EditorViewModel.Errors), nameof(EditorViewModel.Roots),
                nameof(EditorViewModel.VisibleNodes),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task Opening_a_file_over_a_selection_also_raises_PropertyChanged_for_the_cleared_selection()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", Valid).Returns("game.tokens.json", Valid));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Speed");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await editor.OpenAsync(TestContext.Current.CancellationToken);

        changed.ShouldContain(nameof(EditorViewModel.SelectedNode));
        changed.ShouldContain(nameof(EditorViewModel.Details));
    }

    // The user chose the file, so a file past the loader's default 16 MB limit still opens with its tokens.
    [Fact]
    public async Task A_file_over_the_default_size_limit_opens_with_its_tokens()
    {
        var large = "{\"Speed\": {\"$type\": \"number\", \"$value\": 120}" + new string(' ', 17 * 1024 * 1024) + "}";
        var editor = new EditorViewModel(new FakeFileAccess().Returns("large.tokens.json", large));

        var opened = await editor.OpenAsync(TestContext.Current.CancellationToken);

        opened.ShouldBeTrue();
        editor.Errors.ShouldBeEmpty();
        editor.Roots.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_malformed_file_opens_with_its_error_listed()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("broken.tokens.json", Truncated));

        var opened = await editor.OpenAsync(TestContext.Current.CancellationToken);

        opened.ShouldBeTrue();
        editor.FileName.ShouldBe("broken.tokens.json");
        editor.Document.ShouldNotBeNull();
        var error = editor.Errors.ShouldHaveSingleItem();
        error.Kind.ShouldBe(TokenErrorKind.MalformedJson);
        error.Severity.ShouldBe(TokenErrorSeverity.Error);
        error.Line.ShouldBe(4);
    }

    [Fact]
    public async Task A_file_with_token_problems_opens_with_each_problem_listed_at_its_path()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("notes.tokens.json", WithNoteMember));

        await editor.OpenAsync(TestContext.Current.CancellationToken);

        var error = editor.Errors.ShouldHaveSingleItem();
        error.Kind.ShouldBe(TokenErrorKind.InvalidMember);
        error.Severity.ShouldBe(TokenErrorSeverity.Warning);
        error.Path.ShouldBe("Speed");
    }

    [Fact]
    public async Task Opening_a_second_file_replaces_the_first()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("broken.tokens.json", Truncated).Returns("game.tokens.json", Valid));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        var first = editor.Document;

        await editor.OpenAsync(TestContext.Current.CancellationToken);

        editor.FileName.ShouldBe("game.tokens.json");
        editor.Document.ShouldNotBeSameAs(first);
        editor.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancelling_the_open_keeps_the_current_file_and_raises_nothing()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("game.tokens.json", Valid).Cancels());
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        var document = editor.Document;
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        var opened = await editor.OpenAsync(TestContext.Current.CancellationToken);

        opened.ShouldBeFalse();
        editor.FileName.ShouldBe("game.tokens.json");
        editor.Document.ShouldBeSameAs(document);
        changed.ShouldBeEmpty();
    }

    [Fact]
    public void A_null_file_access_throws()
    {
        Should.Throw<ArgumentNullException>(() => new EditorViewModel(null!)).ParamName.ShouldBe("fileAccess");
    }
}

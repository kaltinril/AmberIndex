using System.Linq;
using System.Text.Json;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>T12.1.1: <c>amberindex check</c> exits 0 clean, 1 with errors and 2 for an unreadable path or bad usage.</summary>
public sealed class CheckTests
{
    private static readonly InMemoryFiles Files = new InMemoryFiles()
        .Add("game.tokens.json", TokenFiles.Base)
        .Add("hard.tokens.json", TokenFiles.Hard)
        .Add("broken.tokens.json", TokenFiles.Broken)
        .Add("warning.tokens.json", TokenFiles.WarningOnly)
        .Add("comment.tokens.json", TokenFiles.WithComment);

    [Fact]
    public void A_clean_file_exits_0_with_nothing_on_stdout()
    {
        var result = Tool.Run(Files, "check", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("1 file checked: 0 errors, 0 warnings\n");
    }

    [Fact]
    public void A_file_with_errors_exits_1_and_prints_each_errors_file_line_column_kind_and_path()
    {
        var result = Tool.Run(Files, "check", "broken.tokens.json");

        result.ExitCode.ShouldBe(1);
        var lines = Lines(result.Stdout);
        lines.Length.ShouldBe(2);
        lines[0].ShouldStartWith("broken.tokens.json:3:26: error MissingAliasTarget Enemy.Speed: ", Case.Sensitive);
        lines[1].ShouldStartWith("broken.tokens.json:4:5: error MissingType Enemy.Spread: ", Case.Sensitive);
        result.Stderr.ShouldBe("1 file checked: 2 errors, 0 warnings\n");
    }

    [Fact]
    public void Each_file_is_checked_on_its_own()
    {
        var result = Tool.Run(Files, "check", "game.tokens.json", "broken.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(1);
        Lines(result.Stdout).Select(line => line.Split(':')[0]).ShouldBe(["broken.tokens.json", "broken.tokens.json", "hard.tokens.json", "hard.tokens.json"]);
        result.Stderr.ShouldBe("3 files checked: 4 errors, 0 warnings\n");
    }

    [Fact]
    public void Layers_are_checked_as_one_stack_so_an_override_may_rely_on_its_base()
    {
        var result = Tool.Run(Files, "check", "--layer", "game.tokens.json", "--layer", "hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("2 files checked: 0 errors, 0 warnings\n");
    }

    [Fact]
    public void An_error_in_a_layer_names_that_layers_file()
    {
        var result = Tool.Run(Files, "check", "--layer", "game.tokens.json", "--layer", "broken.tokens.json");

        result.ExitCode.ShouldBe(1);
        var lines = Lines(result.Stdout);
        lines.Length.ShouldBe(2);
        lines[0].ShouldStartWith("game.tokens.json:7:28: error DependsOnBrokenToken Enemy.Boss.Speed: ", Case.Sensitive);
        lines[1].ShouldStartWith("broken.tokens.json:3:26: error MissingAliasTarget Enemy.Speed: ", Case.Sensitive);
    }

    [Fact]
    public void Warnings_are_printed_but_exit_0()
    {
        var result = Tool.Run(Files, "check", "warning.tokens.json");

        result.ExitCode.ShouldBe(0);
        Lines(result.Stdout).ShouldHaveSingleItem().ShouldStartWith("warning.tokens.json:2:23: warning UnknownType Debug: ", Case.Sensitive);
        result.Stderr.ShouldBe("1 file checked: 0 errors, 1 warning\n");
    }

    [Fact]
    public void Strict_rejects_what_lenient_reading_keeps()
    {
        Tool.Run(Files, "check", "comment.tokens.json").ExitCode.ShouldBe(0);

        var result = Tool.Run(Files, "check", "--strict", "comment.tokens.json");

        result.ExitCode.ShouldBe(1);
        Lines(result.Stdout).ShouldHaveSingleItem().ShouldStartWith("comment.tokens.json:2:3: error StrictJsonViolation (root): ", Case.Sensitive);
    }

    [Fact]
    public void An_unreadable_path_exits_2_and_names_it_on_stderr()
    {
        var result = Tool.Run(Files, "check", "game.tokens.json", "missing.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldStartWith("amberindex: cannot read 'missing.tokens.json': ", Case.Sensitive);
    }

    [Fact]
    public void Json_prints_the_schema_to_stdout_and_the_summary_to_stderr()
    {
        var result = Tool.Run(Files, "check", "game.tokens.json", "broken.tokens.json", "--json");

        result.ExitCode.ShouldBe(1);
        result.Stderr.ShouldBe("2 files checked: 2 errors, 0 warnings\n");
        result.Stdout.ShouldEndWith("}\n");
        using var json = JsonDocument.Parse(result.Stdout);
        var root = json.RootElement;
        root.EnumerateObject().Select(p => p.Name).ShouldBe(["files", "errors"]);
        root.GetProperty("files").EnumerateArray().Select(f => f.GetString()).ShouldBe(["game.tokens.json", "broken.tokens.json"]);
        var errors = root.GetProperty("errors").EnumerateArray().ToArray();
        errors.Length.ShouldBe(2);
        var first = errors[0];
        first.EnumerateObject().Select(p => p.Name).ShouldBe(["file", "path", "kind", "severity", "line", "column", "message"]);
        first.GetProperty("file").GetString().ShouldBe("broken.tokens.json");
        first.GetProperty("path").GetString().ShouldBe("Enemy.Speed");
        first.GetProperty("kind").GetString().ShouldBe("MissingAliasTarget");
        first.GetProperty("severity").GetString().ShouldBe("error");
        first.GetProperty("line").GetInt32().ShouldBe(3);
        first.GetProperty("column").GetInt32().ShouldBe(26);
        first.GetProperty("message").GetString().ShouldNotBeNullOrEmpty();
        errors[1].GetProperty("kind").GetString().ShouldBe("MissingType");
    }

    [Fact]
    public void Json_for_a_clean_file_lists_no_errors()
    {
        var result = Tool.Run(Files, "check", "--json", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("""{"files":["game.tokens.json"],"errors":[]}""" + "\n");
    }

    [Fact]
    public void A_document_level_error_prints_document_for_its_path()
    {
        var result = Tool.Run(new InMemoryFiles().Add("truncated.tokens.json", TokenFiles.Truncated), "check", "truncated.tokens.json");

        result.ExitCode.ShouldBe(1);
        Lines(result.Stdout).ShouldHaveSingleItem().ShouldStartWith("truncated.tokens.json:2:13: error MalformedJson (document): ", Case.Sensitive);
    }

    [Fact]
    public void Json_writes_a_document_level_error_with_a_null_path()
    {
        var result = Tool.Run(new InMemoryFiles().Add("truncated.tokens.json", TokenFiles.Truncated), "check", "--json", "truncated.tokens.json");

        using var json = JsonDocument.Parse(result.Stdout);
        json.RootElement.GetProperty("errors")[0].GetProperty("path").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static string[] Lines(string text) => text.Split('\n', System.StringSplitOptions.RemoveEmptyEntries);
}

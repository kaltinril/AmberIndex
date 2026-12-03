using System.Linq;
using System.Text.Json;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>T12.2.1: <c>amberindex diff</c> prints the paths whose resolved values differ, never formatting.</summary>
public sealed class DiffTests
{
    private const string Before = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Armor": { "$value": 5 },
            "Boss": { "Speed": { "$value": "{Enemy.Speed}" } }
          }
        }

        """;

    private const string After = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 150 },
            "Health": { "$value": 100 },
            "Boss": { "Speed": { "$value": "{Enemy.Speed}" } }
          }
        }

        """;

    // Before with other indentation, key order, line endings and a new description: no resolved value differs.
    private const string Reformatted =
        "{\r\n\t\"Enemy\": {\r\n\t\t\"Boss\": { \"Speed\": { \"$value\": \"{Enemy.Speed}\" } },\r\n\t\t\"Armor\": { \"$value\": 5 },\r\n" +
        "\t\t\"Speed\": { \"$description\": \"Walk speed\", \"$value\": 120 },\r\n\t\t\"$type\": \"number\"\r\n\t}\r\n}\r\n";

    private const string Easy = """
        {
          "Enemy": {
            "Speed": { "$value": 90 }
          }
        }

        """;

    private const string BrokenAfter = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": "{Enemy.Missing}" },
            "Armor": { "$value": 5 },
            "Boss": { "Speed": { "$value": "{Enemy.Speed}" } }
          }
        }

        """;

    private static readonly InMemoryFiles Files = new InMemoryFiles()
        .Add("a.tokens.json", Before)
        .Add("b.tokens.json", After)
        .Add("reformatted.tokens.json", Reformatted)
        .Add("broken.tokens.json", BrokenAfter)
        .Add("base.tokens.json", TokenFiles.Base)
        .Add("hard.tokens.json", TokenFiles.Hard)
        .Add("easy.tokens.json", Easy);

    [Fact]
    public void Diff_prints_added_removed_and_changed_paths_with_old_and_new_values_and_exits_1()
    {
        var result = Tool.Run(Files, "diff", "a.tokens.json", "b.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stderr.ShouldBeEmpty();
        result.Stdout.ShouldBe(
            "changed Enemy.Speed: 120 -> 150\n" +
            "added Enemy.Health: 100\n" +
            "changed Enemy.Boss.Speed: 120 -> 150\n" +
            "removed Enemy.Armor: 5\n");
    }

    [Fact]
    public void Diff_prints_nothing_and_exits_0_when_only_formatting_differs()
    {
        var result = Tool.Run(Files, "diff", "a.tokens.json", "reformatted.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void Diff_of_a_file_with_itself_prints_nothing()
    {
        var result = Tool.Run(Files, "diff", "base.tokens.json", "base.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void Diff_json_prints_each_change_with_its_old_and_new_type_and_value()
    {
        var result = Tool.Run(Files, "diff", "--json", "a.tokens.json", "b.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBe(
            """{"changes":[""" +
            """{"path":"Enemy.Speed","kind":"changed","old":{"type":"number","value":120},"new":{"type":"number","value":150}},""" +
            """{"path":"Enemy.Health","kind":"added","old":null,"new":{"type":"number","value":100}},""" +
            """{"path":"Enemy.Boss.Speed","kind":"changed","old":{"type":"number","value":120},"new":{"type":"number","value":150}},""" +
            """{"path":"Enemy.Armor","kind":"removed","old":{"type":"number","value":5},"new":null}""" +
            "]}\n");
        using var parsed = JsonDocument.Parse(result.Stdout);
    }

    [Fact]
    public void Diff_json_with_no_changes_prints_an_empty_list()
    {
        var result = Tool.Run(Files, "diff", "--json", "a.tokens.json", "reformatted.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("""{"changes":[]}""" + "\n");
    }

    [Fact]
    public void Diff_compares_two_layer_stacks()
    {
        var result = Tool.Run(
            Files, "diff", "--from", "base.tokens.json", "--from", "hard.tokens.json", "--to", "base.tokens.json", "--to", "easy.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBe(
            "changed Enemy.Speed: 180 -> 90\n" +
            "changed Enemy.Boss.Speed: 180 -> 90\n" +
            "removed Enemy.Armor: 5\n");
    }

    [Fact]
    public void Diff_warns_on_stderr_when_a_side_has_errors()
    {
        var result = Tool.Run(Files, "diff", "a.tokens.json", "broken.tokens.json");

        result.Stderr.ShouldBe("amberindex: broken.tokens.json has 2 errors; run amberindex check\n");
    }

    [Fact]
    public void Diff_with_an_unreadable_file_exits_2()
    {
        var result = Tool.Run(Files, "diff", "a.tokens.json", "nope.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldStartWith("amberindex: cannot read 'nope.tokens.json': ", Case.Sensitive);
    }
}

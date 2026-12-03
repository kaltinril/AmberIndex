using System.Linq;
using System.Text.Json;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>T12.1.1: <c>amberindex list</c> prints each token's path and type, through a layer stack.</summary>
public sealed class ListTests
{
    private static readonly InMemoryFiles Files = new InMemoryFiles()
        .Add("game.tokens.json", TokenFiles.Base)
        .Add("hard.tokens.json", TokenFiles.Hard);

    [Fact]
    public void List_prints_every_token_path_and_type_and_no_groups()
    {
        var result = Tool.Run(Files, "list", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stderr.ShouldBeEmpty();
        result.Stdout.ShouldBe("Enemy.Speed\tnumber\nEnemy.Spread\tnumber\nEnemy.Boss.Speed\tnumber\ncolor.accent\tcolor\n");
    }

    [Fact]
    public void List_type_filters_by_type()
    {
        var result = Tool.Run(Files, "list", "game.tokens.json", "--type", "number");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("Enemy.Speed\tnumber\nEnemy.Spread\tnumber\nEnemy.Boss.Speed\tnumber\n");
    }

    [Fact]
    public void List_reads_the_files_as_one_layer_stack()
    {
        var result = Tool.Run(Files, "list", "--layer", "game.tokens.json", "--layer", "hard.tokens.json", "--type", "number");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("Enemy.Speed\tnumber\nEnemy.Spread\tnumber\nEnemy.Boss.Speed\tnumber\nEnemy.Armor\tnumber\n");
    }

    [Fact]
    public void List_json_names_the_layer_file_that_writes_each_token_last()
    {
        var result = Tool.Run(Files, "list", "game.tokens.json", "hard.tokens.json", "--type", "number", "--json");

        result.ExitCode.ShouldBe(0);
        using var json = JsonDocument.Parse(result.Stdout);
        var tokens = json.RootElement.GetProperty("tokens").EnumerateArray().ToArray();
        tokens.Select(t => t.GetProperty("path").GetString()).ShouldBe(["Enemy.Speed", "Enemy.Spread", "Enemy.Boss.Speed", "Enemy.Armor"]);
        tokens[0].EnumerateObject().Select(p => p.Name).ShouldBe(["path", "type", "file"]);
        tokens.Select(t => t.GetProperty("file").GetString()).ShouldBe(["hard.tokens.json", "game.tokens.json", "game.tokens.json", "hard.tokens.json"]);
        tokens[0].GetProperty("type").GetString().ShouldBe("number");
    }

    [Fact]
    public void List_with_no_match_prints_nothing_and_exits_0()
    {
        var result = Tool.Run(Files, "list", "game.tokens.json", "--type", "shadow");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
    }
}

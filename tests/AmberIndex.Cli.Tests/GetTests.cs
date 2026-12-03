using System.Linq;
using System.Text.Json;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>T12.1.1: <c>amberindex get</c> prints a path's resolved value through a layer stack; the later layer wins.</summary>
public sealed class GetTests
{
    private static readonly InMemoryFiles Files = new InMemoryFiles()
        .Add("base.tokens.json", TokenFiles.Base)
        .Add("Hard.tokens.json", TokenFiles.Hard)
        .Add("broken.tokens.json", TokenFiles.Broken);

    [Fact]
    public void Get_prints_the_value_the_later_layer_gives()
    {
        var result = Tool.Run(Files, "get", "Enemy.Speed", "--layer", "base.tokens.json", "--layer", "Hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stderr.ShouldBeEmpty();
        result.Stdout.ShouldBe("180\n");
    }

    [Fact]
    public void Get_resolves_an_alias_after_the_layers_merge()
    {
        var result = Tool.Run(Files, "get", "Enemy.Boss.Speed", "--layer", "base.tokens.json", "--layer", "Hard.tokens.json");

        result.Stdout.ShouldBe("180\n");
    }

    [Fact]
    public void Get_prints_a_composite_value_on_one_line_keeping_its_number_text()
    {
        var result = Tool.Run(Files, "get", "color.accent", "base.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("""{"colorSpace":"srgb","components":[1,0.50,0]}""" + "\n");
    }

    [Fact]
    public void Get_json_prints_the_path_type_value_and_defining_file()
    {
        var result = Tool.Run(Files, "get", "Enemy.Speed", "--layer", "base.tokens.json", "--layer", "Hard.tokens.json", "--json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("""{"path":"Enemy.Speed","type":"number","value":180,"file":"Hard.tokens.json"}""" + "\n");
    }

    [Fact]
    public void Get_for_a_missing_path_exits_1_and_says_so_on_stderr()
    {
        var result = Tool.Run(Files, "get", "Enemy.Nope", "base.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("amberindex: no token 'Enemy.Nope'\n");
    }

    [Fact]
    public void Get_for_a_group_exits_1()
    {
        var result = Tool.Run(Files, "get", "Enemy", "base.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stderr.ShouldBe("amberindex: 'Enemy' is a group, not a token\n");
    }

    [Fact]
    public void Get_for_a_token_in_error_exits_1_and_prints_its_errors()
    {
        var result = Tool.Run(Files, "get", "Enemy.Speed", "broken.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBeEmpty();
        var lines = result.Stderr.Split('\n', System.StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldBe("amberindex: 'Enemy.Speed' has no value");
        lines.Skip(1).ShouldHaveSingleItem().ShouldStartWith("broken.tokens.json:3:26: error MissingAliasTarget Enemy.Speed: ", Case.Sensitive);
    }

    [Fact]
    public void Get_for_an_unreadable_layer_exits_2()
    {
        var result = Tool.Run(Files, "get", "Enemy.Speed", "--layer", "base.tokens.json", "--layer", "easy.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stderr.ShouldStartWith("amberindex: cannot read 'easy.tokens.json': ", Case.Sensitive);
    }
}

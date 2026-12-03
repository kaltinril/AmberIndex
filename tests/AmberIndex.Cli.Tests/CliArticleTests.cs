using System;
using System.IO;
using System.Text;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>Every command and output docs/articles/cli.md shows, run on the article's example files.</summary>
public sealed class CliArticleTests
{
    private const string MissingType =
        "No type can be determined for this token: it has no $type, its value names no token whose type it takes, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.";

    private static readonly InMemoryFiles Files = new InMemoryFiles()
        .Add("game.tokens.json", Example("game.tokens.json"))
        .Add("hard.tokens.json", Example("hard.tokens.json"));

    [Fact]
    public void Check_a_clean_file()
    {
        var result = Tool.Run(Files, "check", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("1 file checked: 0 errors, 0 warnings\n");
    }

    [Fact]
    public void Check_an_override_file_alone()
    {
        var result = Tool.Run(Files, "check", "hard.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBe(
            "hard.tokens.json:3:5: error MissingType Enemy.Speed: " + MissingType + "\n" +
            "hard.tokens.json:4:5: error MissingType Enemy.Armor: " + MissingType + "\n");
        result.Stderr.ShouldBe("1 file checked: 2 errors, 0 warnings\n");
    }

    [Fact]
    public void Check_the_override_on_its_base()
    {
        var result = Tool.Run(Files, "check", "--layer", "game.tokens.json", "--layer", "hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stderr.ShouldBe("2 files checked: 0 errors, 0 warnings\n");
    }

    [Fact]
    public void Check_json()
    {
        var result = Tool.Run(Files, "check", "hard.tokens.json", "--json");

        result.Stdout.ShouldBe(
            """{"files":["hard.tokens.json"],"errors":[""" +
            """{"file":"hard.tokens.json","path":"Enemy.Speed","kind":"MissingType","severity":"error","line":3,"column":5,"message":""" + "\"" + MissingType + "\"}," +
            """{"file":"hard.tokens.json","path":"Enemy.Armor","kind":"MissingType","severity":"error","line":4,"column":5,"message":""" + "\"" + MissingType + "\"}" +
            "]}\n");
    }

    [Fact]
    public void List_numbers_through_the_stack()
    {
        var result = Tool.Run(Files, "list", "game.tokens.json", "hard.tokens.json", "--type", "number");

        result.Stdout.ShouldBe("Enemy.Speed\tnumber\nEnemy.Spread\tnumber\nEnemy.Boss.Speed\tnumber\nEnemy.Armor\tnumber\n");
    }

    [Fact]
    public void Get_through_the_stack()
    {
        Tool.Run(Files, "get", "Enemy.Boss.Speed", "--layer", "game.tokens.json", "--layer", "hard.tokens.json").Stdout.ShouldBe("180\n");
        Tool.Run(Files, "get", "Enemy.Boss.Speed", "game.tokens.json", "hard.tokens.json", "--json").Stdout
            .ShouldBe("""{"path":"Enemy.Boss.Speed","type":"number","value":180,"file":"game.tokens.json"}""" + "\n");
        Tool.Run(Files, "get", "color.accent", "game.tokens.json").Stdout.ShouldBe("""{"colorSpace":"srgb","components":[1,0.5,0]}""" + "\n");
    }

    [Fact]
    public void Diff_two_stacks()
    {
        var result = Tool.Run(Files, "diff", "--from", "game.tokens.json", "--to", "game.tokens.json", "--to", "hard.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBe("changed Enemy.Speed: 120 -> 180\nchanged Enemy.Boss.Speed: 120 -> 180\nadded Enemy.Armor: 5\n");
        Tool.Run(Files, "diff", "--from", "game.tokens.json", "--to", "game.tokens.json", "--to", "hard.tokens.json", "--json").Stdout.ShouldBe(
            """{"changes":[""" +
            """{"path":"Enemy.Speed","kind":"changed","old":{"type":"number","value":120},"new":{"type":"number","value":180}},""" +
            """{"path":"Enemy.Boss.Speed","kind":"changed","old":{"type":"number","value":120},"new":{"type":"number","value":180}},""" +
            """{"path":"Enemy.Armor","kind":"added","old":null,"new":{"type":"number","value":5}}""" +
            "]}\n");
    }

    [Fact]
    public void Set_a_value()
    {
        var files = ExampleFiles();

        var result = Tool.Run(files, "set", "Enemy.Speed", "150", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("game.tokens.json\n");
        Encoding.UTF8.GetString(files.Bytes("game.tokens.json"))
            .ShouldBe(Example("game.tokens.json").Replace("\"Speed\": { \"$value\": 120,", "\"Speed\": { \"$value\": 150,", StringComparison.Ordinal));
    }

    [Fact]
    public void Rename_through_the_stack()
    {
        var files = ExampleFiles();

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "game.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("game.tokens.json\nhard.tokens.json\n");
        var game = Encoding.UTF8.GetString(files.Bytes("game.tokens.json"));
        game.ShouldContain("\"Pace\": { \"$value\": 120,", Case.Sensitive);
        game.ShouldContain("\"Speed\": { \"$value\": \"{Enemy.Pace}\" }", Case.Sensitive);
        Encoding.UTF8.GetString(files.Bytes("hard.tokens.json")).ShouldContain("\"Pace\": { \"$value\": 180 }", Case.Sensitive);
    }

    [Fact]
    public void A_refused_rename()
    {
        var files = ExampleFiles();

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Spread", "game.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stderr.ShouldBe("amberindex: cannot rename Enemy.Speed: DuplicateKey: 'Enemy.Spread' already exists.\n");
        files.Writes.ShouldBeEmpty();
        Tool.Run(files, "rename", "Enemy.Speed", "Spread", "game.tokens.json", "--json").Stdout
            .ShouldBe("""{"written":[],"error":{"kind":"DuplicateKey","path":"Enemy.Speed","message":"'Enemy.Spread' already exists."}}""" + "\n");
        Tool.Run(files, "set", "Enemy.Speed", "150", "game.tokens.json", "--json").Stdout
            .ShouldBe("""{"written":["game.tokens.json"],"error":null}""" + "\n");
    }

    private static InMemoryFiles ExampleFiles() => new InMemoryFiles()
        .Add("game.tokens.json", Example("game.tokens.json"))
        .Add("hard.tokens.json", Example("hard.tokens.json"));

    private static string Example(string name)
    {
        using var stream = typeof(CliArticleTests).Assembly.GetManifestResourceStream("DocExamples/" + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

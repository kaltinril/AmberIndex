using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>
/// T12.3.1: <c>amberindex set</c>, <c>rename</c> and <c>move</c> write exactly the bytes the library's edits produce; a
/// refused edit exits 1 with the library's error and leaves every file unchanged byte for byte.
/// </summary>
public sealed class EditTests
{
    // Every kind of reference a rename or move rewrites: an alias, a $ref pointer and $extends.
    private const string References = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Boss": {
              "Speed": { "$value": "{Enemy.Speed}" },
              "Pace": { "$ref": "#/Enemy/Speed/$value" }
            }
          },
          "Elite": { "$extends": "{Enemy}" },
          "Tuning": { "$type": "number" }
        }

        """;

    [Fact]
    public void Set_writes_the_bytes_the_library_writes_and_lists_the_file()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);
        var expected = Library(set => set.Layers[0].SetRawValue("Enemy.Speed", "150"), TokenFiles.Base);

        var result = Tool.Run(files, "set", "Enemy.Speed", "150", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stderr.ShouldBeEmpty();
        result.Stdout.ShouldBe("game.tokens.json\n");
        Encoding.UTF8.GetString(expected[0]).ShouldContain("\"Speed\": { \"$value\": 150 }", Case.Sensitive);
        files.Bytes("game.tokens.json").ShouldBe(expected[0]);
    }

    [Fact]
    public void Set_takes_a_composite_value_as_json()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);
        const string Blue = """{ "colorSpace": "srgb", "components": [0, 0, 1] }""";
        var expected = Library(set => set.Layers[0].SetRawValue("color.accent", Blue), TokenFiles.Base);

        var result = Tool.Run(files, "set", "color.accent", Blue, "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        files.Bytes("game.tokens.json").ShouldBe(expected[0]);
    }

    [Fact]
    public void Set_takes_a_negative_number_as_the_value_not_as_an_option()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);
        var expected = Library(set => set.Layers[0].SetRawValue("Enemy.Spread", "-0.5"), TokenFiles.Base);

        var result = Tool.Run(files, "set", "Enemy.Spread", "-0.5", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        files.Bytes("game.tokens.json").ShouldBe(expected[0]);
    }

    [Fact]
    public void Set_through_a_stack_edits_only_the_layer_that_writes_the_token_last()
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard);
        var expected = Library(set => set.Layers[1].SetRawValue("Enemy.Speed", "200"), TokenFiles.Base, TokenFiles.Hard);

        var result = Tool.Run(files, "set", "Enemy.Speed", "200", "--layer", "base.tokens.json", "--layer", "hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("hard.tokens.json\n");
        files.Writes.ShouldBe(["hard.tokens.json"]);
        files.Bytes("hard.tokens.json").ShouldBe(expected[1]);
        files.Bytes("base.tokens.json").ShouldBe(Encoding.UTF8.GetBytes(TokenFiles.Base));
    }

    [Fact]
    public void Set_to_the_value_the_token_has_writes_nothing()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);

        var result = Tool.Run(files, "set", "Enemy.Speed", "120", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
        files.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Enemy.Speed", "\"fast\"")]
    [InlineData("Enemy.Missing", "1")]
    [InlineData("Enemy.Speed", "{\"Enemy.Spread\"}")]
    [InlineData("Enemy.Spread", "\"{Enemy.Nowhere}\"")]
    public void A_refused_set_exits_1_with_the_library_error_and_changes_no_file(string path, string value)
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard);
        var before = files.Snapshot();
        var error = LibraryRefusal(set => set.Layers[set.TryGetInfo(path, out var info) ? info.LayerIndex : 1].SetRawValue(path, value), TokenFiles.Base, TokenFiles.Hard);

        var result = Tool.Run(files, "set", path, value, "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("amberindex: cannot set " + path + ": " + Enum.GetName(error.Kind) + ": " + error.Message + "\n");
        files.Writes.ShouldBeEmpty();
        files.Snapshot().ShouldBe(before);
    }

    [Fact]
    public void Set_json_lists_the_written_files_and_no_error()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);

        var result = Tool.Run(files, "set", "Enemy.Speed", "150", "game.tokens.json", "--json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("""{"written":["game.tokens.json"],"error":null}""" + "\n");
    }

    [Fact]
    public void A_refused_edit_with_json_prints_the_error_and_no_written_file()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);
        var error = LibraryRefusal(set => set.Layers[0].SetRawValue("Enemy.Speed", "\"fast\""), TokenFiles.Base);

        var result = Tool.Run(files, "set", "Enemy.Speed", "\"fast\"", "game.tokens.json", "--json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBe(
            """{"written":[],"error":{"kind":"TypeMismatch","path":"Enemy.Speed","message":""" + JsonString.Of(error.Message) + "}}\n");
        using var parsed = JsonDocument.Parse(result.Stdout);
    }

    [Fact]
    public void Rename_rewrites_aliases_pointers_and_extends_as_the_library_does()
    {
        var files = new InMemoryFiles().Add("refs.tokens.json", References);
        var expected = Library(set => set.Rename("Enemy", "Foe"), References);

        var result = Tool.Run(files, "rename", "Enemy", "Foe", "refs.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("refs.tokens.json\n");
        var text = Encoding.UTF8.GetString(expected[0]);
        text.ShouldContain("\"{Foe.Speed}\"", Case.Sensitive);
        text.ShouldContain("\"#/Foe/Speed/$value\"", Case.Sensitive);
        text.ShouldContain("\"$extends\": \"{Foe}\"", Case.Sensitive);
        files.Bytes("refs.tokens.json").ShouldBe(expected[0]);
    }

    [Fact]
    public void Rename_through_a_stack_writes_every_layer_it_changes_in_layer_order()
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard);
        var expected = Library(set => set.Rename("Enemy.Speed", "Pace"), TokenFiles.Base, TokenFiles.Hard);

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("base.tokens.json\nhard.tokens.json\n");
        files.Bytes("base.tokens.json").ShouldBe(expected[0]);
        files.Bytes("hard.tokens.json").ShouldBe(expected[1]);
    }

    [Fact]
    public void Rename_writes_only_the_layers_it_changes()
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard);

        var result = Tool.Run(files, "rename", "color.accent", "ink", "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("base.tokens.json\n");
        files.Writes.ShouldBe(["base.tokens.json"]);
    }

    [Theory]
    [InlineData("rename", "Enemy.Speed", "Spread")]
    [InlineData("rename", "Enemy.Speed", "a.b")]
    [InlineData("rename", "Enemy.Nowhere", "Pace")]
    [InlineData("move", "Enemy.Speed", "color")]
    [InlineData("move", "Enemy.Speed", "Nowhere")]
    public void A_refused_rename_or_move_exits_1_with_the_library_error_and_changes_no_file(string command, string path, string target)
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard);
        var before = files.Snapshot();
        var error = LibraryRefusal(set => command == "move" ? set.Move(path, target) : set.Rename(path, target), TokenFiles.Base, TokenFiles.Hard);

        var result = Tool.Run(files, command, path, target, "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("amberindex: cannot " + command + " " + path + ": " + Enum.GetName(error.Kind) + ": " + error.Message + "\n");
        files.Writes.ShouldBeEmpty();
        files.Snapshot().ShouldBe(before);
    }

    [Fact]
    public void Move_rewrites_references_as_the_library_does()
    {
        var files = new InMemoryFiles().Add("refs.tokens.json", References);
        var expected = Library(set => set.Move("Enemy.Speed", "Tuning"), References);

        var result = Tool.Run(files, "move", "Enemy.Speed", "Tuning", "refs.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("refs.tokens.json\n");
        Encoding.UTF8.GetString(expected[0]).ShouldContain("\"{Tuning.Speed}\"", Case.Sensitive);
        files.Bytes("refs.tokens.json").ShouldBe(expected[0]);
    }

    [Fact]
    public void Move_to_the_root_group_takes_an_empty_group_path()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);
        var expected = Library(set => set.Move("Enemy.Boss.Speed", ""), TokenFiles.Base);

        var result = Tool.Run(files, "move", "Enemy.Boss.Speed", "", "game.tokens.json");

        result.ExitCode.ShouldBe(0);
        files.Bytes("game.tokens.json").ShouldBe(expected[0]);
    }

    [Fact]
    public void A_failed_write_restores_the_files_already_written_and_exits_2()
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard).FailWritesTo("hard.tokens.json");
        var before = files.Snapshot();

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe(
            "amberindex: cannot write 'hard.tokens.json': The disk is full.\n" +
            "amberindex: restored 'base.tokens.json'; no file is changed\n");
        files.Writes.ShouldBe(["base.tokens.json", "hard.tokens.json", "base.tokens.json"]);
        files.Snapshot().ShouldBe(before);
    }

    [Fact]
    public void A_write_that_fails_part_way_restores_that_file_too()
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard).FailWritesTo("hard.tokens.json", count: 1, partway: true);
        var before = files.Snapshot();

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe(
            "amberindex: cannot write 'hard.tokens.json': The disk is full.\n" +
            "amberindex: restored 'base.tokens.json', 'hard.tokens.json'; no file is changed\n");
        files.Snapshot().ShouldBe(before);
    }

    [Fact]
    public void A_file_that_cannot_be_restored_is_named_and_no_file_is_said_to_be_unchanged()
    {
        var files = new InMemoryFiles().Add("base.tokens.json", TokenFiles.Base).Add("hard.tokens.json", TokenFiles.Hard).FailWritesTo("hard.tokens.json", partway: true);

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "base.tokens.json", "hard.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stderr.ShouldBe(
            "amberindex: cannot write 'hard.tokens.json': The disk is full.\n" +
            "amberindex: cannot restore 'hard.tokens.json': The disk is full.\n" +
            "amberindex: restored 'base.tokens.json'; 'hard.tokens.json' could not be restored\n");
        files.Bytes("base.tokens.json").ShouldBe(Encoding.UTF8.GetBytes(TokenFiles.Base));
    }

    [Fact]
    public void An_edit_with_an_unreadable_file_exits_2_and_writes_nothing()
    {
        var files = new InMemoryFiles().Add("game.tokens.json", TokenFiles.Base);

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "game.tokens.json", "nope.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldStartWith("amberindex: cannot read 'nope.tokens.json': ", Case.Sensitive);
        files.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(new[] { "set", "Enemy.Speed" }, "set needs a token path and a value")]
    [InlineData(new[] { "set", "Enemy.Speed", "150" }, "set needs at least one file")]
    [InlineData(new[] { "rename", "Enemy.Speed" }, "rename needs a token path and a new name")]
    [InlineData(new[] { "move", "Enemy.Speed", "--layer", "a.tokens.json" }, "move needs a token path and a group path")]
    [InlineData(new[] { "rename", "Enemy.Speed", "Pace", "--type", "number", "a.tokens.json" }, "rename does not take --type")]
    public void Bad_edit_usage_exits_2_and_says_why_on_stderr(string[] args, string reason)
    {
        var files = new InMemoryFiles().Add("a.tokens.json", TokenFiles.Base);

        var result = Tool.Run(files, args);

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldStartWith("amberindex: " + reason, Case.Sensitive);
        files.Writes.ShouldBeEmpty();
    }

    // What the library writes for each layer when the edit is made on the same files directly, as one stack.
    private static byte[][] Library(Func<TokenSet, TokenEditResult> edit, params string[] layers)
    {
        var set = new TokenSet();
        set.SetLayers(layers.Select(layer => TokenDocument.Load(layer)));
        var result = edit(set);
        result.Error.ShouldBeNull();
        return set.Layers.Select(document => document.ToUtf8Bytes()).ToArray();
    }

    private static TokenError LibraryRefusal(Func<TokenSet, TokenEditResult> edit, params string[] layers)
    {
        var set = new TokenSet();
        set.SetLayers(layers.Select(layer => TokenDocument.Load(layer)));
        return edit(set).Error.ShouldNotBeNull();
    }
}

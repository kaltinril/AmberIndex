using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>
/// The tool expands <c>*</c> and <c>?</c> in a file argument's file name itself, because Windows shells do not: matches
/// sorted ordinally, a pattern that names an existing file read as that file, no match a usage error.
/// </summary>
public sealed class WildcardTests
{
    private static readonly InMemoryFiles Files = new InMemoryFiles()
        .Add("Content/b.tokens.json", TokenFiles.Hard)
        .Add("Content/a.tokens.json", TokenFiles.Base)
        .Add("Content/B.tokens.json", TokenFiles.Base)
        .Add("Content/notes.txt", "{}")
        .Add("Content/Sub/c.tokens.json", TokenFiles.Base)
        .Add("Other/d.tokens.json", TokenFiles.Base)
        .Add("top.tokens.json", TokenFiles.Base)
        .Add("odd*.tokens.json", TokenFiles.Base)
        .Add("odd-x.tokens.json", TokenFiles.Base)
        .Add("Layers/1-base.tokens.json", TokenFiles.Base)
        .Add("Layers/2-hard.tokens.json", TokenFiles.Hard);

    [Fact]
    public void A_star_in_the_file_name_expands_to_the_matching_files_of_that_folder_sorted_ordinally()
    {
        var result = Tool.Run(Files, "check", "Content/*.tokens.json", "--json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldStartWith("""{"files":["Content/B.tokens.json","Content/a.tokens.json","Content/b.tokens.json"],""", Case.Sensitive);
    }

    [Fact]
    public void A_question_mark_matches_one_character()
    {
        var result = Tool.Run(Files, "check", "Content/?.tokens.json", "--json");

        result.Stdout.ShouldStartWith("""{"files":["Content/B.tokens.json","Content/a.tokens.json","Content/b.tokens.json"],""", Case.Sensitive);
        Tool.Run(Files, "check", "Content/??.tokens.json").ExitCode.ShouldBe(2);
    }

    [Fact]
    public void A_pattern_with_no_folder_matches_in_the_current_folder()
    {
        var result = Tool.Run(Files, "check", "t*.tokens.json", "--json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldStartWith("""{"files":["top.tokens.json"],""", Case.Sensitive);
    }

    [Fact]
    public void Matching_is_case_sensitive()
    {
        var result = Tool.Run(Files, "check", "Content/a.TOKENS.json*");

        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void A_wildcard_skips_dotfiles_unless_the_pattern_starts_with_a_dot()
    {
        var files = new InMemoryFiles()
            .Add("Content/a.tokens.json", TokenFiles.Base)
            .Add("Content/._a.tokens.json", "AppleDouble resource fork, not JSON")
            .Add("Content/.b.tokens.json", TokenFiles.Base);

        var plain = Tool.Run(files, "check", "Content/*.tokens.json", "--json");
        plain.ExitCode.ShouldBe(0);
        plain.Stdout.ShouldStartWith("""{"files":["Content/a.tokens.json"],""", Case.Sensitive);

        var dotted = Tool.Run(files, "check", "Content/.*.tokens.json", "--json");
        dotted.Stdout.ShouldStartWith("""{"files":["Content/._a.tokens.json","Content/.b.tokens.json"],""", Case.Sensitive);
    }

    [Fact]
    public void A_pattern_that_names_an_existing_file_reads_that_file()
    {
        var result = Tool.Run(Files, "check", "odd*.tokens.json", "--json");

        result.Stdout.ShouldStartWith("""{"files":["odd*.tokens.json"],""", Case.Sensitive);
    }

    [Fact]
    public void A_pattern_nothing_matches_exits_2_before_any_output()
    {
        var result = Tool.Run(Files, "check", "top.tokens.json", "Content/*.json5", "Missing/*.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("amberindex: no file matches 'Content/*.json5'\namberindex: no file matches 'Missing/*.tokens.json'\n");
    }

    [Fact]
    public void Each_expanded_positional_file_is_checked_on_its_own()
    {
        var result = Tool.Run(Files, "check", "Layers/*.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldContain("Layers/2-hard.tokens.json:3:5: error MissingType Enemy.Speed: ", Case.Sensitive);
    }

    [Fact]
    public void An_expanded_layer_pattern_adds_its_matches_to_the_stack_in_order()
    {
        Tool.Run(Files, "check", "--layer", "Layers/*.tokens.json").ExitCode.ShouldBe(0);
        Tool.Run(Files, "get", "Enemy.Speed", "--layer", "Layers/*.tokens.json").Stdout.ShouldBe("180\n");
        Tool.Run(Files, "list", "Layers/*.tokens.json", "--type", "number").Stdout.ShouldContain("Enemy.Armor\tnumber\n", Case.Sensitive);
    }

    [Fact]
    public void Each_diff_side_expands_into_its_stack()
    {
        var result = Tool.Run(Files, "diff", "--from", "Layers/1-*.tokens.json", "--to", "Layers/*.tokens.json");

        result.ExitCode.ShouldBe(1);
        result.Stdout.ShouldBe("changed Enemy.Speed: 120 -> 180\nchanged Enemy.Boss.Speed: 120 -> 180\nadded Enemy.Armor: 5\n");
    }

    [Fact]
    public void A_positional_diff_operand_may_be_a_pattern_that_matches_one_file()
    {
        var result = Tool.Run(Files, "diff", "Layers/1-*.tokens.json", "t*.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBeEmpty();
    }

    // A pattern would otherwise turn one side of diff <a> <b> into a stack without saying so.
    [Fact]
    public void A_positional_diff_operand_that_matches_several_files_is_a_usage_error()
    {
        var result = Tool.Run(Files, "diff", "Layers/*.tokens.json", "top.tokens.json");

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldBe("amberindex: 'Layers/*.tokens.json' matches 2 files; diff compares two files, or two stacks with --from and --to\n");
    }

    [Fact]
    public void An_edit_expands_its_files_into_its_stack()
    {
        var files = new InMemoryFiles().Add("Layers/1-base.tokens.json", TokenFiles.Base).Add("Layers/2-hard.tokens.json", TokenFiles.Hard);

        var result = Tool.Run(files, "rename", "Enemy.Speed", "Pace", "Layers/*.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("Layers/1-base.tokens.json\nLayers/2-hard.tokens.json\n");
    }
}

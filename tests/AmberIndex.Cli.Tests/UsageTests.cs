using System;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>T12.1.1: usage, help and bad arguments; bad usage exits 2 with the reason on stderr.</summary>
public sealed class UsageTests
{
    [Fact]
    public void No_arguments_prints_usage_to_stderr_and_exits_2()
    {
        var result = Tool.Run(new InMemoryFiles());

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldContain("Usage: amberindex <command>", Case.Sensitive);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public void Help_prints_usage_to_stdout_and_exits_0(string flag)
    {
        var result = Tool.Run(new InMemoryFiles(), flag);

        result.ExitCode.ShouldBe(0);
        result.Stderr.ShouldBeEmpty();
        result.Stdout.ShouldContain("Usage: amberindex <command>", Case.Sensitive);
        foreach (var command in new[] { "check", "list", "get", "diff", "set", "rename", "move" })
        {
            result.Stdout.ShouldContain("  " + command + " ", Case.Sensitive);
        }
    }

    [Fact]
    public void Help_after_a_command_prints_usage_and_exits_0()
    {
        var result = Tool.Run(new InMemoryFiles(), "check", "--help");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldContain("Usage: amberindex <command>", Case.Sensitive);
    }

    [Theory]
    [InlineData(new[] { "lint", "a.tokens.json" }, "unknown command 'lint'")]
    [InlineData(new[] { "check", "--verbose", "a.tokens.json" }, "unknown option '--verbose'")]
    [InlineData(new[] { "check" }, "check needs at least one file")]
    [InlineData(new[] { "list", "a.tokens.json", "--type" }, "--type needs a value")]
    [InlineData(new[] { "list", "a.tokens.json", "--from", "b.tokens.json" }, "list does not take --from")]
    [InlineData(new[] { "get", "Enemy.Speed" }, "get needs at least one file")]
    [InlineData(new[] { "get" }, "get needs a token path")]
    [InlineData(new[] { "diff", "a.tokens.json" }, "diff needs two files, or --from and --to")]
    [InlineData(new[] { "diff", "a.tokens.json", "b.tokens.json", "--from", "c.tokens.json" }, "diff needs two files, or --from and --to")]
    public void Bad_usage_exits_2_and_says_why_on_stderr(string[] args, string reason)
    {
        var result = Tool.Run(new InMemoryFiles().Add("a.tokens.json", TokenFiles.Base).Add("b.tokens.json", TokenFiles.Base), args);

        result.ExitCode.ShouldBe(2);
        result.Stdout.ShouldBeEmpty();
        result.Stderr.ShouldStartWith("amberindex: " + reason, Case.Sensitive);
        result.Stderr.ShouldContain("amberindex --help", Case.Sensitive);
    }

    [Fact]
    public void A_double_dash_ends_the_options()
    {
        var result = Tool.Run(new InMemoryFiles().Add("--odd.tokens.json", TokenFiles.Base), "check", "--", "--odd.tokens.json");

        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Every_error_kind_has_its_enum_name()
    {
        foreach (var kind in Enum.GetValues<TokenErrorKind>())
        {
            ErrorKindNames.Of(kind).ShouldBe(Enum.GetName(kind));
        }
    }
}

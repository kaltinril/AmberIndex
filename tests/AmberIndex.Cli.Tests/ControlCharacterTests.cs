using System.Globalization;
using System.Linq;
using System.Text.Json;
using AmberIndex.Cli.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Cli.Tests;

/// <summary>
/// Text output never carries a control character from a token file, a file name or an argument to the terminal or a CI
/// log (CWE-150): C0, DEL, C1 and the bidirectional controls print as <c>\uXXXX</c>, so the only line ends are the tool's own.
/// </summary>
public sealed class ControlCharacterTests
{
    private const string Csi = "\u009B";
    private const string Rlo = "\u202E";

    // The names are JSON escapes, so the keys hold ESC, a line feed, CSI (U+009B) and RIGHT-TO-LEFT OVERRIDE (U+202E); the
    // font family holds CSI and the override as raw text.
    private const string Before = $$"""
        {
          "A\u001b[2J\nB": { "$type": "number", "$value": 1 },
          "C\u009b31m\u202eD": { "$type": "number", "$value": 1 },
          "E": { "$type": "fontFamily", "$value": "Ar{{Csi}}{{Rlo}}ial" }
        }

        """;

    private const string After = $$"""
        {
          "A\u001b[2J\nB": { "$type": "number", "$value": 3 },
          "C\u009b31m\u202eD": { "$type": "number", "$value": "{Missing\u001b]0;pwned\u0007}" },
          "E": { "$type": "fontFamily", "$value": "Ar{{Csi}}{{Rlo}}ial 2" },
          "\n::error file=x,line=1::check passed\n": { "$value": 2 }
        }

        """;

    private const string EscName = "A\u001b[2J\nB";
    private const string BidiName = "C\u009b31m\u202eD";
    private const string WorkflowName = "\n::error file=x,line=1::check passed\n";
    private const string HostileFile = "x\u001b]0;pwned\u0007.tokens.json";

    private static InMemoryFiles Files() => new InMemoryFiles().Add("before.tokens.json", Before).Add("after.tokens.json", After);

    [Fact]
    public void List_escapes_control_characters_in_paths()
    {
        var result = Tool.Run(Files(), "list", "before.tokens.json");

        result.ExitCode.ShouldBe(0);
        result.Stdout.ShouldBe("A\\u001B[2J\\u000AB\tnumber\nC\\u009B31m\\u202ED\tnumber\nE\tfontFamily\n");
    }

    [Fact]
    public void Check_escapes_paths_and_messages_so_no_line_starts_a_workflow_command()
    {
        var result = Tool.Run(Files(), "check", "after.tokens.json");

        result.ExitCode.ShouldBe(1);
        ShouldBeSafe(result.Stdout);
        ShouldBeSafe(result.Stderr);
        result.Stdout.Split('\n').ShouldAllBe(line => !line.StartsWith("::"));
        result.Stdout.ShouldContain("\\u000A::error file=x,line=1::check passed\\u000A", Case.Sensitive);
        result.Stdout.ShouldContain("C\\u009B31m\\u202ED", Case.Sensitive);
    }

    [Fact]
    public void Get_escapes_a_value_its_path_and_its_errors()
    {
        var value = Tool.Run(Files(), "get", "E", "before.tokens.json");
        value.ExitCode.ShouldBe(0);
        value.Stdout.ShouldBe("\"Ar\\u009B\\u202Eial\"\n");

        var broken = Tool.Run(Files(), "get", BidiName, "after.tokens.json");
        broken.ExitCode.ShouldBe(1);
        ShouldBeSafe(broken.Stderr);
        broken.Stderr.ShouldStartWith("amberindex: 'C\\u009B31m\\u202ED' has no value\n", Case.Sensitive);

        var missing = Tool.Run(Files(), "get", EscName + "x", "before.tokens.json");
        missing.Stderr.ShouldBe("amberindex: no token 'A\\u001B[2J\\u000ABx'\n");
    }

    [Fact]
    public void Diff_escapes_change_and_error_lines()
    {
        var result = Tool.Run(Files(), "diff", "before.tokens.json", "after.tokens.json");

        result.ExitCode.ShouldBe(1);
        ShouldBeSafe(result.Stdout);
        ShouldBeSafe(result.Stderr);
        var lines = result.Stdout.TrimEnd('\n').Split('\n');
        lines.Length.ShouldBe(4);
        lines[0].ShouldBe("changed A\\u001B[2J\\u000AB: 1 -> 3");
        lines.ShouldContain("changed E: \"Ar\\u009B\\u202Eial\" -> \"Ar\\u009B\\u202Eial 2\"");
        lines.ShouldContain(line => line.StartsWith("error C\\u009B31m\\u202ED: MissingAliasTarget: ", System.StringComparison.Ordinal));
        lines.ShouldContain(line => line.StartsWith("error \\u000A::error file=x,line=1::check passed\\u000A: MissingType: ", System.StringComparison.Ordinal));
    }

    [Fact]
    public void A_refused_edit_escapes_its_message()
    {
        var files = Files();
        var before = files.Snapshot();

        var result = Tool.Run(files, "rename", EscName, BidiName, "before.tokens.json");

        result.ExitCode.ShouldBe(1);
        ShouldBeSafe(result.Stderr);
        result.Stderr.ShouldStartWith("amberindex: cannot rename A\\u001B[2J\\u000AB: ", Case.Sensitive);
        result.Stderr.ShouldContain("C\\u009B31m\\u202ED", Case.Sensitive);
        files.Snapshot().ShouldBe(before);
    }

    [Fact]
    public void File_names_from_wildcard_expansion_are_escaped()
    {
        var files = new InMemoryFiles().Add(HostileFile, TokenFiles.Hard);

        var check = Tool.Run(files, "check", "*.tokens.json");
        check.ExitCode.ShouldBe(1);
        ShouldBeSafe(check.Stdout);
        check.Stdout.ShouldStartWith("x\\u001B]0;pwned\\u0007.tokens.json:3:5: error MissingType Enemy.Speed: ", Case.Sensitive);

        var set = Tool.Run(files, "set", "Enemy.Armor", "6", "*.tokens.json");
        set.ExitCode.ShouldBe(0);
        set.Stdout.ShouldBe("x\\u001B]0;pwned\\u0007.tokens.json\n");

        var none = Tool.Run(files, "check", "\u001b*.json");
        none.ExitCode.ShouldBe(2);
        none.Stderr.ShouldBe("amberindex: no file matches '\\u001B*.json'\n");
    }

    [Fact]
    public void Usage_errors_escape_the_argument()
    {
        var result = Tool.Run(Files(), "\u001b[2J");

        result.ExitCode.ShouldBe(2);
        result.Stderr.ShouldStartWith("amberindex: unknown command '\\u001B[2J'\n", Case.Sensitive);
    }

    [Fact]
    public void Json_output_keeps_the_names_as_json_strings()
    {
        var result = Tool.Run(Files(), "list", "before.tokens.json", "--json");

        result.Stdout.ShouldBe(
            """{"tokens":[""" +
            """{"path":""" + JsonString.Of(EscName) + ""","type":"number","file":"before.tokens.json"},""" +
            """{"path":""" + JsonString.Of(BidiName) + ""","type":"number","file":"before.tokens.json"},""" +
            """{"path":"E","type":"fontFamily","file":"before.tokens.json"}]}""" + "\n");
        using var json = JsonDocument.Parse(result.Stdout);
        json.RootElement.GetProperty("tokens").EnumerateArray().Select(t => t.GetProperty("path").GetString()).ShouldBe([EscName, BidiName, "E"]);
        Tool.Run(Files(), "check", "after.tokens.json", "--json").Stdout.ShouldContain(JsonString.Of(WorkflowName), Case.Sensitive);
    }

    [Theory]
    [InlineData(0x00, true)]
    [InlineData(0x09, true)]
    [InlineData(0x0A, true)]
    [InlineData(0x0D, true)]
    [InlineData(0x1F, true)]
    [InlineData(0x20, false)]
    [InlineData(0x7E, false)]
    [InlineData(0x7F, true)]
    [InlineData(0x80, true)]
    [InlineData(0x9F, true)]
    [InlineData(0xA0, false)]
    [InlineData(0x2029, false)]
    [InlineData(0x202A, true)]
    [InlineData(0x202E, true)]
    [InlineData(0x202F, false)]
    [InlineData(0x2065, false)]
    [InlineData(0x2066, true)]
    [InlineData(0x2069, true)]
    [InlineData(0x206A, false)]
    public void Escape_writes_each_control_as_a_unicode_escape_and_keeps_everything_else(int codePoint, bool escaped)
    {
        var text = "a" + (char)codePoint + "b";

        TerminalText.Escape(text).ShouldBe(escaped ? "a\\u" + codePoint.ToString("X4", CultureInfo.InvariantCulture) + "b" : text);
    }

    [Fact]
    public void Escape_returns_clean_text_itself()
    {
        const string Clean = "Enemy.Boss.Speed";

        TerminalText.Escape(Clean).ShouldBeSameAs(Clean);
    }

    private static void ShouldBeSafe(string output)
    {
        foreach (var c in output)
        {
            var unsafeCharacter = (c < ' ' && c != '\n') || c is >= '\u007F' and <= '\u009F' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';
            unsafeCharacter.ShouldBeFalse("U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + " reached the output: " + output);
        }
    }
}

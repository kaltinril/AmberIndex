using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Hostile input (CWE-400): the generated source and diagnostics stay linear in the token file. A long group name or type
/// is written a fixed number of times, never once per token under it, and past a size cap the generator writes no
/// accessors and says so.
/// </summary>
public sealed class OutputSizeTests
{
    [Fact]
    public void A_long_group_name_is_written_a_fixed_number_of_times_whatever_it_holds()
    {
        var (small, smallJson) = Generate(names: 1000, length: 1000);
        var (large, largeJson) = Generate(names: 2000, length: 2000);

        Occurrences(small.Source, 1000).ShouldBe(3);
        Occurrences(large.Source, 2000).ShouldBe(3);
        Occurrences(large.Diagnostics, 2000).ShouldBe(0);
        Occurrences(large.Source, 2000, 'y').ShouldBe(0);

        // Twice the names and twice the name length: about twice the source and diagnostics, never four times.
        ((double)largeJson / smallJson).ShouldBeInRange(1.9, 2.1);
        ((double)large.Source.Length / small.Source.Length).ShouldBeLessThan(2.2);
        ((double)large.Diagnostics.Length / small.Diagnostics.Length).ShouldBeLessThan(2.2);
    }

    [Fact]
    public void Past_the_size_cap_no_accessor_is_generated_and_a_warning_says_why()
    {
        const string Json = """{"$type": "number", "Enemy": {"Speed": {"$value": 1}, "Armor": {"$value": 2}, "Boss": {"Eye": {"$value": 3}}}, "max-hp": {"$value": 4}, "max_hp": {"$value": 5}}""";
        var full = TypedTokensEmitter.Emit("C:/game/game.tokens.json", Json, "GameTokens", "Game");

        var capped = TypedTokensEmitter.Emit("C:/game/game.tokens.json", Json, "GameTokens", "Game", full.Source.Length - 1);

        capped.Source.ShouldNotContain("Speed", Case.Sensitive);
        capped.Source.ShouldContain("public static void Initialize(global::AmberIndex.TokenSet tokens)", Case.Sensitive);
        full.Diagnostics.Select(d => d.Descriptor.Id).ShouldBe(["AMB1001", "AMB1001"]);
        capped.Diagnostics.Select(d => (d.Descriptor.Id, d.Descriptor.DefaultSeverity)).ShouldBe([("AMB1003", DiagnosticSeverity.Warning)]);
        capped.Diagnostics[^1].Message.ShouldBe(
            "The accessors for game.tokens.json would be more than " + (full.Source.Length - 1).ToString("N0", CultureInfo.InvariantCulture)
            + " characters of source, so none are generated; split the file.");
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(capped.Source, new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp9), cancellationToken: TestContext.Current.CancellationToken);
        Compilation().AddSyntaxTrees(tree).GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();

        TypedTokensEmitter.Emit("C:/game/game.tokens.json", Json, "GameTokens", "Game", full.Source.Length).Source.ShouldBe(full.Source);
    }

    // A group whose long name holds that many tokens, half of them in pairs that share an identifier, and a group of that many tokens
    // with a long type no reader knows; the source and the diagnostics' messages, and the file's length.
    private static ((string Source, string Diagnostics) Output, int Json) Generate(int names, int length)
    {
        var group = new string('g', length);
        var json = new StringBuilder("{\"").Append(group).Append("\": {\"$type\": \"number\"");
        for (var i = 0; i < names; i++)
        {
            var name = (i % 4) switch { 0 => $"c{i}-x", 1 => $"c{i - 1}_x", _ => $"t{i}" };
            json.Append(", \"").Append(name).Append("\": {\"$value\": 1}");
        }

        json.Append("}, \"other\": {\"$type\": \"x").Append('y', length).Append('"');
        for (var i = 0; i < names; i++)
        {
            json.Append(CultureInfo.InvariantCulture, $", \"u{i}\": {{\"$value\": 1}}");
        }

        var text = json.Append("}}").ToString();
        var (sources, _, diagnostics) = Run(new TokenFile("C:/game/game.tokens.json", text, "GameTokens", "Game"));
        var messages = string.Concat(diagnostics.Select(d => d.GetMessage(CultureInfo.InvariantCulture)));
        return ((sources.Single().Value, messages), text.Length);
    }

    private static int Occurrences(string text, int length, char c = 'g') =>
        System.Text.RegularExpressions.Regex.Matches(text, c + "{" + length.ToString(CultureInfo.InvariantCulture) + "}").Count;
}

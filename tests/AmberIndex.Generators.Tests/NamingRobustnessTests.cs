using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Hostile input for F09.3 and F09.4: many names sharing one identifier, or many broken tokens with huge names, cost one
/// short diagnostic each, so the report stays linear in the file.
/// </summary>
public sealed class NamingRobustnessTests
{
    [Fact]
    public void Thousands_of_broken_tokens_with_huge_names_report_one_short_diagnostic_each()
    {
        // About 14 MB: under the loader's default 16 MB limit (T13.1.1), which would otherwise report the whole file once.
        const int Count = 2000;
        var json = new StringBuilder("{");
        for (var i = 0; i < Count; i++)
        {
            json.Append(i == 0 ? "" : ", ").Append('"').Append('n', 7_000).Append(i.ToString(CultureInfo.InvariantCulture)).Append("\": {\"$value\": 1}");
        }

        var (_, _, diagnostics) = Run(new TokenFile("C:/game/game.tokens.json", json.Append('}').ToString(), "GameTokens"));

        diagnostics.Length.ShouldBe(Count);
        diagnostics.ShouldAllBe(d => d.Id == "AMB0017" && d.GetMessage(CultureInfo.InvariantCulture).Length < 400);
    }

    // A file past the core's size limit is one short diagnostic, not one per token and not a silent empty class.
    [Fact]
    public void A_file_over_the_size_limit_reports_one_short_diagnostic()
    {
        var json = new StringBuilder("{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"b\": {\"$value\": 1}");
        json.Append(' ', (16 * 1024 * 1024) - json.Length).Append('}');

        var (_, _, diagnostics) = Run(new TokenFile("C:/game/game.tokens.json", json.ToString(), "GameTokens"));

        diagnostics.Select(d => (d.Id, d.Severity, d.Descriptor.Title.ToString(CultureInfo.InvariantCulture))).ShouldBe([("AMB0041", DiagnosticSeverity.Error, "FileTooLarge")]);
        diagnostics[0].GetMessage(CultureInfo.InvariantCulture).Length.ShouldBeLessThan(400);
    }

    [Fact]
    public void Thousands_of_names_sharing_one_identifier_report_linearly()
    {
        // 8^4 names, every one of which becomes a_b_c_d_e.
        const string Separators = "- +*!#%&";
        var json = new StringBuilder("{\"g\": {\"$type\": \"number\"");
        var count = 0;
        foreach (var s1 in Separators)
        {
            foreach (var s2 in Separators)
            {
                foreach (var s3 in Separators)
                {
                    foreach (var s4 in Separators)
                    {
                        json.Append(CultureInfo.InvariantCulture, $", \"a{s1}b{s2}c{s3}d{s4}e\": {{\"$value\": 1}}");
                        count++;
                    }
                }
            }
        }

        var (sources, _, diagnostics) = Run(new TokenFile("C:/game/game.tokens.json", json.Append("}}").ToString(), "GameTokens"));

        diagnostics.Length.ShouldBe(count);
        diagnostics.ShouldAllBe(d => d.Id == "AMB1001" && d.GetMessage(CultureInfo.InvariantCulture).Length < 200);
        sources["GameTokens.g.cs"].ShouldNotContain("a_b_c_d_e", Case.Sensitive);
    }
}

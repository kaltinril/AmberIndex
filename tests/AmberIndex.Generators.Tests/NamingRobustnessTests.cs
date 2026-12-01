using System.Globalization;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Hostile input for F09.3: many names sharing one identifier cost one diagnostic each, and no diagnostic grows with the
/// number of names it collides with, so the report stays linear in the file.
/// </summary>
public sealed class NamingRobustnessTests
{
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

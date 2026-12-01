using System.IO;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's one-value-many-systems article (docs/articles/one-value-many-systems.md), run and checked.</summary>
public sealed class ManySystemsSnippets
{
    #region consumers
    // Three systems that know nothing about each other, each reading the same token.
    public static float ReflectionStrength(TokenSet tokens) => tokens.GetSingle("Water.Submersion");

    public static double MovementResistance(TokenSet tokens) => 1 + (2 * tokens.GetDouble("Water.Submersion"));

    public static bool IsSwimming(TokenSet tokens) =>
        tokens.GetDouble("Water.Submersion") >= tokens.GetDouble("Water.SwimThreshold");
    #endregion

    [Fact]
    public void Every_system_reads_the_one_value()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("water.tokens.json")));

        #region shallow
        float reflection = ReflectionStrength(tokens); // 0.35
        double resistance = MovementResistance(tokens); // 1.7
        bool swimming = IsSwimming(tokens);             // false: 0.35 is below the 0.6 threshold
        #endregion

        reflection.ShouldBe(0.35f);
        resistance.ShouldBe(1.7, tolerance: 1e-12);
        swimming.ShouldBeFalse();
    }

    [Fact]
    public void A_level_override_moves_every_system_at_once()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(DocExamples.ReadBytes("water.tokens.json")));

        using Stream deepLake = DocExamples.OpenRead("deep-lake.tokens.json");

        #region deep
        tokens.AddLayer(TokenDocument.Load(deepLake)); // the level's override file

        float reflection = ReflectionStrength(tokens); // 0.8
        double resistance = MovementResistance(tokens); // 2.6
        bool swimming = IsSwimming(tokens);             // true
        #endregion

        reflection.ShouldBe(0.8f);
        resistance.ShouldBe(2.6, tolerance: 1e-12);
        swimming.ShouldBeTrue();
    }
}

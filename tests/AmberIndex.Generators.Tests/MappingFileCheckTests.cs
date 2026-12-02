using System.Collections.Immutable;
using System.Linq;
using AmberIndex.Generators.ObjectTokens;
using AmberIndex.Generators.TokenMapping;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// T06.6.3 (the file checks): a <c>[TokenMappable(typeof(T), File = "...", BasePath = "...")]</c> context whose token file
/// is an <c>AdditionalFiles</c> item gets a warning for each member with no token in that file and each token of a type
/// the member cannot read, read with the core's own reader and matching rules. Also: both mapping generators' results
/// compare by value, so Roslyn reuses them when an edit leaves them as they were.
/// </summary>
public sealed class MappingFileCheckTests
{
    private const string Usings = "using System; using AmberIndex; using AmberIndex.Mapping;\n";

    private const string Models = """
        namespace Game
        {
            public sealed class Eye { public float Spread { get; set; } }
            public sealed class Boss
            {
                public double Speed { get; set; }
                public float Size { get; set; }
                public Eye Eye { get; set; } = new Eye();
                public double Armor { get; set; }
                public TimeSpan WindUp { get; set; }
                [TokenPath("Shared.Gravity")] public double Gravity { get; set; }
            }
            [TokenMappable(typeof(Boss), File = "tokens/game.tokens.json", BasePath = "Boss")] public static partial class Context { }
        }
        """;

    private const string Tokens = """
        {
          "Shared": { "Gravity": { "$type": "number", "$value": 9.8 } },
          "Boss": {
            "Speed": { "$type": "number", "$value": 120 },
            "Size": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
            "Eye": { "$type": "number", "$value": 1 },
            "WindUp": { "$type": "duration", "$value": { "value": 1, "unit": "s" } }
          }
        }
        """;

    [Fact]
    public void Members_with_no_token_and_tokens_of_another_type_are_warnings()
    {
        var diagnostics = Diagnostics(Models, new TokenFile("C:/game/tokens/game.tokens.json", Tokens));

        diagnostics.Select(d => (d.Id, d.Severity)).ShouldBe([
            ("AMB0612", DiagnosticSeverity.Warning),
            ("AMB0612", DiagnosticSeverity.Warning),
            ("AMB0611", DiagnosticSeverity.Warning),
        ]);
        var messages = diagnostics.Select(d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        messages[0].ShouldContain("'Boss.Size'", Case.Sensitive);
        messages[0].ShouldContain("'dimension'", Case.Sensitive);
        messages[1].ShouldContain("'Boss.Eye'", Case.Sensitive);
        messages[2].ShouldContain("'Boss.Armor'", Case.Sensitive);
        messages[2].ShouldContain("tokens/game.tokens.json", Case.Sensitive);
    }

    [Fact]
    public void A_file_that_is_not_an_additional_file_is_a_warning()
    {
        var diagnostics = Diagnostics(Models, new TokenFile("C:/game/other.tokens.json", Tokens));

        diagnostics.Select(d => d.Id).ShouldBe(["AMB0613"]);
    }

    // Two AdditionalFiles items ending in the requested path: neither is chosen, and the warning names both.
    [Fact]
    public void A_file_that_matches_two_additional_files_is_a_warning_naming_both()
    {
        var diagnostics = Diagnostics(Models, new TokenFile("C:/game/tokens/game.tokens.json", Tokens), new TokenFile("C:/game/hard/tokens/game.tokens.json", Tokens));

        diagnostics.Select(d => (d.Id, d.Severity)).ShouldBe([("AMB0615", DiagnosticSeverity.Warning)]);
        var message = diagnostics.Single().GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        message.ShouldContain("tokens/game.tokens.json", Case.Sensitive);
        message.ShouldContain("C:/game/tokens/game.tokens.json", Case.Sensitive);
        message.ShouldContain("C:/game/hard/tokens/game.tokens.json", Case.Sensitive);
    }

    // A glob and an explicit Include can list one file twice: it is one file, so it is checked, not ambiguous.
    [Fact]
    public void A_file_listed_twice_is_checked_once()
    {
        var file = new TokenFile("C:/game/tokens/game.tokens.json", Tokens);
        CSharpGeneratorDriver.Create(
                [new TokenMappingGenerator().AsSourceGenerator()],
                [file, new TokenFile(file.Path, Tokens)],
                new CSharpParseOptions(LanguageVersion.CSharp9),
                OptionsFor(file))
            .RunGeneratorsAndUpdateCompilation(Compilation(Usings + Models), out _, out var diagnostics, TestContext.Current.CancellationToken);

        diagnostics.Select(d => d.Id).ShouldBe(["AMB0612", "AMB0612", "AMB0611"]);
    }

    // Only the additional files a context names reach the file check, so a change to any other leaves it cached.
    [Fact]
    public void A_change_to_an_additional_file_no_context_names_leaves_the_file_check_cached()
    {
        var file = new TokenFile("C:/game/tokens/game.tokens.json", Tokens);
        var other = new TokenFile("C:/game/notes.txt", "first");
        var compilation = Compilation(Usings + Models);
        var driver = CSharpGeneratorDriver.Create(
                [new TokenMappingGenerator().AsSourceGenerator()],
                [file, other],
                new CSharpParseOptions(LanguageVersion.CSharp9),
                OptionsFor(file, other),
                new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true))
            .RunGenerators(compilation, TestContext.Current.CancellationToken);

        driver = driver.ReplaceAdditionalText(other, new TokenFile("C:/game/notes.txt", "second")).RunGenerators(compilation, TestContext.Current.CancellationToken);

        var steps = driver.GetRunResult().Results.Single().TrackedSteps[TokenMappingGenerator.FileCheckStep];
        var reasons = steps.SelectMany(step => step.Outputs).Select(output => output.Reason).ToArray();
        reasons.ShouldNotBeEmpty();
        reasons.ShouldAllBe(reason => reason == IncrementalStepRunReason.Cached);
    }

    [Fact]
    public void Without_a_file_nothing_is_checked()
    {
        var diagnostics = Diagnostics(Models.Replace(", File = \"tokens/game.tokens.json\", BasePath = \"Boss\"", string.Empty), new TokenFile("C:/game/tokens/game.tokens.json", Tokens));

        diagnostics.ShouldBeEmpty();
    }

    // Like Phase 09's T09.1.1: an edit elsewhere in the compilation leaves both mapping generators' outputs cached.
    [Fact]
    public void An_unrelated_edit_leaves_the_mapping_generators_cached()
    {
        var source = Usings + Models + "\nnamespace Game { [TokenSerializable(typeof(Boss))] public static partial class Writer { } }";
        var file = new TokenFile("C:/game/tokens/game.tokens.json", Tokens);
        var driver = CSharpGeneratorDriver.Create(
                [new TokenMappingGenerator().AsSourceGenerator(), new ObjectTokensGenerator().AsSourceGenerator()],
                [file],
                new CSharpParseOptions(LanguageVersion.CSharp9),
                OptionsFor(file),
                new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true))
            .RunGenerators(Compilation(source), TestContext.Current.CancellationToken);

        driver = driver.RunGenerators(Compilation(source, "class Unrelated { }"), TestContext.Current.CancellationToken);

        var results = driver.GetRunResult().Results;
        results.Length.ShouldBe(2);
        foreach (var result in results)
        {
            var reasons = result.TrackedOutputSteps.SelectMany(step => step.Value).SelectMany(run => run.Outputs).Select(output => output.Reason).ToArray();
            reasons.ShouldNotBeEmpty();
            reasons.ShouldAllBe(reason => reason == IncrementalStepRunReason.Cached || reason == IncrementalStepRunReason.Unchanged);
        }
    }

    private static ImmutableArray<Diagnostic> Diagnostics(string models, params TokenFile[] files)
    {
        CSharpGeneratorDriver.Create(
                [new TokenMappingGenerator().AsSourceGenerator()],
                files,
                new CSharpParseOptions(LanguageVersion.CSharp9),
                OptionsFor(files))
            .RunGeneratorsAndUpdateCompilation(Compilation(Usings + models), out _, out var diagnostics, TestContext.Current.CancellationToken);
        return diagnostics;
    }
}

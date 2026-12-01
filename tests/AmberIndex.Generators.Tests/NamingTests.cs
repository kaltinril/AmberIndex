using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// F09.3: token and group names become valid, deterministic C# identifiers, and a name that cannot get its own identifier
/// is reported, never silently overwritten (phase-09 Decisions, F09.3).
/// </summary>
public sealed class NamingTests
{
    private const string Path = "C:/game/game.tokens.json";

    [Fact]
    public void Names_become_valid_identifiers()
    {
        var (sources, output, diagnostics) = Run(new TokenFile(Path, """
            {"names": {"$type": "number",
              "my speed": {"$value": 1}, "max-hp": {"$value": 2}, "2x": {"$value": 3}, "class": {"$value": 4},
              "Speed": {"$value": 5}, "speed": {"$value": 6}, "Equals": {"$value": 7}, "café": {"$value": 8},
              "a\u200Db": {"$value": 9}, "accent": {"$root": {"$value": 10}}}}
            """, "GameTokens", "Game.Tokens"));

        // Speed and speed are valid DTCG, and the core's warning about them is the only report (F09.4).
        diagnostics.Select(d => d.Id).ShouldBe(["AMB0009"]);
        var source = sources["GameTokens.g.cs"];
        foreach (var (identifier, path) in new[]
        {
            ("my_speed", "__path1 + \".my speed\""), ("max_hp", "__path1 + \".max-hp\""), ("_2x", "__path1 + \".2x\""), ("@class", "__path1 + \".class\""),
            ("Speed", "__path1 + \".Speed\""), ("speed", "__path1 + \".speed\""), ("Equals", "__path1 + \".Equals\""), ("café", @"__path1 + "".caf\u00e9"""),
            ("a_b", @"__path1 + "".a\u200db"""), ("Root", "__path2 + \".$root\""),
        })
        {
            source.ShouldContain($" {identifier} => __h_{identifier.TrimStart('@')} ??= __Set.Single({path});", Case.Sensitive);
        }

        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        Latest(source).ShouldBeEmpty();
    }

    // Each name that shares its identifier with a sibling gets a warning and no accessor, whatever the order, so no token
    // silently answers for another; a group loses its whole class.
    [Fact]
    public void Names_that_share_an_identifier_are_reported_and_left_out()
    {
        var (sources, output, diagnostics) = Run(new TokenFile(Path, """
            {"Enemy": {"$type": "number",
              "max-hp": {"$value": 1}, "max_hp": {"$value": 2}, "max hp": {"$value": 3},
              "Root": {"$value": 4}, "$root": {"$value": 5}, "Speed": {"$value": 6}},
             "ui-kit": {"$type": "number", "gap": {"$value": 1}},
             "ui_kit": {"$type": "number", "$value": 2}}
            """, "GameTokens", "Game.Tokens"));

        // A class's own names are reported before those of the classes inside it.
        diagnostics.Select(d => (d.Id, d.Severity, d.GetMessage(System.Globalization.CultureInfo.InvariantCulture))).ShouldBe(
        [
            ("AMB1001", DiagnosticSeverity.Warning, "'ui-kit' and 'ui_kit' both become the identifier 'ui_kit', so neither gets an accessor; rename one."),
            ("AMB1001", DiagnosticSeverity.Warning, "'ui_kit' and 'ui-kit' both become the identifier 'ui_kit', so neither gets an accessor; rename one."),
            ("AMB1001", DiagnosticSeverity.Warning, "'Enemy.max-hp' and 'Enemy.max_hp' both become the identifier 'max_hp', so neither gets an accessor; rename one."),
            ("AMB1001", DiagnosticSeverity.Warning, "'Enemy.max_hp' and 'Enemy.max-hp' both become the identifier 'max_hp', so neither gets an accessor; rename one."),
            ("AMB1001", DiagnosticSeverity.Warning, "'Enemy.max hp' and 'Enemy.max-hp' both become the identifier 'max_hp', so neither gets an accessor; rename one."),
            ("AMB1001", DiagnosticSeverity.Warning, "'Enemy.Root' and 'Enemy.$root' both become the identifier 'Root', so neither gets an accessor; rename one."),
            ("AMB1001", DiagnosticSeverity.Warning, "'Enemy.$root' and 'Enemy.Root' both become the identifier 'Root', so neither gets an accessor; rename one."),
        ]);
        diagnostics.ShouldAllBe(d => d.Location.GetLineSpan().Path == Path);

        var source = sources["GameTokens.g.cs"];
        source.ShouldContain("__Set.Single(__path1 + \".Speed\")", Case.Sensitive);
        source.ShouldNotContain("max_hp", Case.Sensitive);
        source.ShouldNotContain("Root", Case.Sensitive);
        source.ShouldNotContain("ui_kit", Case.Sensitive);
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        Latest(source).ShouldBeEmpty();
    }

    // Generated members start with two underscores, the file's class has Initialize, and C# forbids a member named like its
    // class (CS0542): a name that would become one of those is reported and left out.
    [Fact]
    public void Reserved_identifiers_are_reported_and_left_out()
    {
        var (sources, output, diagnostics) = Run(new TokenFile(Path, """
            {"Initialize": {"$type": "number", "$value": 1}, "__set": {"$type": "number", "$value": 2},
             "GameTokens": {"$type": "number", "$value": 3},
             "Enemy": {"$type": "number", "Enemy": {"$value": 4}, "Initialize": {"$value": 5}, "__Reset": {"$value": 6}, "--gap": {"$value": 7}}}
            """, "GameTokens", "Game.Tokens"));

        diagnostics.Select(d => (d.Id, d.Severity, d.GetMessage(System.Globalization.CultureInfo.InvariantCulture))).ShouldBe(
        [
            ("AMB1002", DiagnosticSeverity.Warning, "'Initialize' becomes the identifier 'Initialize', which the generated class GameTokens uses, so it gets no accessor; rename it."),
            ("AMB1002", DiagnosticSeverity.Warning, "'__set' becomes the identifier '__set', which the generated class GameTokens uses, so it gets no accessor; rename it."),
            ("AMB1002", DiagnosticSeverity.Warning, "'GameTokens' becomes the identifier 'GameTokens', which the generated class GameTokens uses, so it gets no accessor; rename it."),
            ("AMB1002", DiagnosticSeverity.Warning, "'Enemy.Enemy' becomes the identifier 'Enemy', which the generated class Enemy uses, so it gets no accessor; rename it."),
            ("AMB1002", DiagnosticSeverity.Warning, "'Enemy.__Reset' becomes the identifier '__Reset', which the generated class Enemy uses, so it gets no accessor; rename it."),
            ("AMB1002", DiagnosticSeverity.Warning, "'Enemy.--gap' becomes the identifier '__gap', which the generated class Enemy uses, so it gets no accessor; rename it."),
        ]);

        var source = sources["GameTokens.g.cs"];
        source.ShouldContain("public static global::AmberIndex.SingleTokenHandle Initialize => __h_Initialize ??= __Set.Single(__path1 + \".Initialize\");", Case.Sensitive);
        source.ShouldNotContain("__Set.Single(\"Initialize\")", Case.Sensitive);
        source.ShouldNotContain("\".Enemy\"", Case.Sensitive);
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        Latest(source).ShouldBeEmpty();
    }

    // Consumers build with warnings as errors at the latest language version.
    private static Diagnostic[] Latest(string source) =>
        [.. Compilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: TestContext.Current.CancellationToken))
            .GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning)];
}

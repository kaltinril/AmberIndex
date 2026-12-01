using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// The generator's Unity build (Roslyn 3.8, the core's sources compiled in against System.Text.Json 6.0.0-preview; phase-09
/// Decisions, T09.1.2) generates exactly what the default build generates. It is loaded on its own, beside the default
/// build this project references, and driven through Roslyn's <see cref="ISourceGenerator"/> interface.
/// </summary>
public sealed class UnityBuildTests
{
    private const string Game = """
        {"Enemy": {"$type": "number", "Speed": {"$value": 120}, "Boss": {"Eye": {"$value": "{Enemy.Speed}"}}},
         "brand": {"primary": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [1, 0, 0]}}, "$root": {"$type": "number", "$value": 1}},
         "space": {"$type": "dimension", "small": {"$value": {"value": 4, "unit": "px"}}, "wide": {"$value": {"value": 2, "unit": "em"}}}}
        """;

    [Fact]
    public void The_Unity_build_generates_what_the_default_build_generates()
    {
        var file = new TokenFile("C:/game/game.tokens.json", Game, "GameTokens", "Game.Tokens");
        var unity = UnityGenerator();
        unity.GetType().Assembly.Location.ShouldContain("roslyn3.8", Case.Sensitive);

        var (sources, _, diagnostics) = Run(file);
        var driver = CSharpGeneratorDriver.Create([unity], [file], new CSharpParseOptions(LanguageVersion.CSharp9), OptionsFor(file))
            .RunGenerators(Compilation(), TestContext.Current.CancellationToken);

        var result = driver.GetRunResult().Results.Single();
        result.GeneratedSources.Single().SourceText.ToString().ShouldBe(sources.Single().Value);
        diagnostics.Select(d => d.Id).ShouldBe(["AMB0036"]);
        result.Diagnostics.Select(d => d.ToString()).ShouldBe(diagnostics.Select(d => d.ToString()));
    }

    // The Unity build of AmberIndex.Generators from its own folder; Roslyn and System.Text.Json come from this process, as a
    // compiler host provides them.
    private static ISourceGenerator UnityGenerator()
    {
        var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Release" : "Debug";
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AmberIndex.slnx")))
        {
            directory = directory.Parent;
        }

        var path = Path.Combine(directory!.FullName, "src", "AmberIndex.Generators", "bin", configuration, "roslyn3.8", "netstandard2.0", "AmberIndex.Generators.dll");
        File.Exists(path).ShouldBeTrue(path);
        var context = new UnityLoadContext(path);
        var type = context.LoadFromAssemblyPath(path).GetType("AmberIndex.Generators.TypedTokensGenerator", throwOnError: true)!;
        return (ISourceGenerator)Activator.CreateInstance(type)!;
    }

    private sealed class UnityLoadContext(string path) : AssemblyLoadContext(isCollectible: true)
    {
        private readonly string directory = Path.GetDirectoryName(path)!;

        protected override Assembly? Load(AssemblyName name)
        {
            var local = Path.Combine(directory, name.Name + ".dll");
            return name.Name is "AmberIndex.Generators" && File.Exists(local) ? LoadFromAssemblyPath(local) : null;
        }
    }
}

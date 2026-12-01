using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// A token named like a member the generator writes itself (__set, __Set, __Reset, __pathN) keeps its accessor, and its
/// handle's field never takes such a member's place: the file compiles at C# 9, on both builds of the generator, and every
/// accessor reads its own token.
/// </summary>
public sealed class GeneratedMemberNameTests
{
    private const string Json = """
        {"$type": "number",
         "set": {"$value": 1}, "Set": {"$value": 2}, "Reset": {"$value": 3}, "path1": {"$value": 4},
         "a": {"path1": {"$value": 5}, "set": {"$value": 6}, "Reset": {"$value": 7},
               "b": {"path1": {"$value": 8}, "path2": {"$value": 9}, "Set": {"$value": 10}, "x": {"$value": 11},
                     "c": {"path2": {"$value": 12}, "path3": {"$value": 13}, "y": {"$value": 14}}}}}
        """;

    [Fact]
    public void Tokens_named_like_generated_members_compile_and_read_their_own_values()
    {
        var file = new TokenFile("C:/game/game.tokens.json", Json, "GameTokens", "Game");
        var (sources, output, diagnostics) = Run(file);
        diagnostics.Select(d => d.Id).ShouldBe(["AMB0009"]);
        var unity = CSharpGeneratorDriver.Create([UnityGenerator("AmberIndex.Generators.TypedTokensGenerator")], [file], new CSharpParseOptions(LanguageVersion.CSharp9), OptionsFor(file))
            .RunGenerators(Compilation(), TestContext.Current.CancellationToken);
        unity.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString().ShouldBe(sources.Single().Value);

        using var assembly = new MemoryStream();
        var emitted = output.Emit(assembly, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var type = Assembly.Load(assembly.ToArray()).GetType("Game.GameTokens", throwOnError: true)!;
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(Json));
        type.GetMethod("Initialize")!.Invoke(null, [tokens]);

        Read(type, "set").ShouldBe(1);
        Read(type, "Set").ShouldBe(2);
        Read(type, "Reset").ShouldBe(3);
        Read(type, "path1").ShouldBe(4);
        Read(type, "a.path1").ShouldBe(5);
        Read(type, "a.set").ShouldBe(6);
        Read(type, "a.Reset").ShouldBe(7);
        Read(type, "a.b.path1").ShouldBe(8);
        Read(type, "a.b.path2").ShouldBe(9);
        Read(type, "a.b.Set").ShouldBe(10);
        Read(type, "a.b.x").ShouldBe(11);
        Read(type, "a.b.c.path2").ShouldBe(12);
        Read(type, "a.b.c.path3").ShouldBe(13);
        Read(type, "a.b.c.y").ShouldBe(14);
    }

    // The value of the accessor at a dot path below the generated class.
    private static float Read(Type root, string path)
    {
        var parts = path.Split('.');
        var type = root;
        foreach (var group in parts.Take(parts.Length - 1))
        {
            type = type.GetNestedType(group)!;
        }

        var handle = (SingleTokenHandle)type.GetProperty(parts[^1], BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        handle.Path.ToString().ShouldBe(path);
        return handle.Value;
    }
}

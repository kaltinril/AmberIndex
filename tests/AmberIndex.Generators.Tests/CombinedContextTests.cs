using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using AmberIndex.Generators.ObjectTokens;
using AmberIndex.Generators.TokenMapping;
using AmberIndex.Mapping;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Phases 05 and 06 together: one context marked both <c>[TokenSerializable]</c> and <c>[TokenMappable]</c> gets both
/// generated parts in one partial class, so their private members must not collide (each part once declared its own
/// <c>__converter0</c> for a converted member, a compile error), and an object it writes reads back through it.
/// </summary>
public sealed class CombinedContextTests
{
    private const string Models = """
        using System;
        using AmberIndex;
        using AmberIndex.Mapping;

        namespace Game
        {
            public struct Rgb
            {
                public byte R;
                public byte G;
                public byte B;
            }

            public sealed class RgbConverter : ITokenConverter<Rgb, TokenColor>
            {
                public TokenColor ToToken(Rgb value) => new TokenColor(TokenColorSpace.Srgb, value.R / 255.0, value.G / 255.0, value.B / 255.0);

                public Rgb FromToken(TokenColor value) => new Rgb { R = (byte)Math.Round((value.Component0 ?? 0) * 255), G = (byte)Math.Round((value.Component1 ?? 0) * 255), B = (byte)Math.Round((value.Component2 ?? 0) * 255) };
            }

            public sealed class Boss
            {
                public double Speed { get; set; } = 120;

                [TokenConverter(typeof(RgbConverter))]
                public Rgb Tint { get; set; } = new Rgb { R = 255 };
            }

            [TokenSerializable(typeof(Boss))]
            [TokenMappable(typeof(Boss))]
            public static partial class Context
            {
            }
        }
        """;

    [Fact]
    public void One_context_that_writes_and_reads_a_converted_member_compiles_and_round_trips()
    {
        var (sources, output, diagnostics) = Run();

        diagnostics.ShouldBeEmpty();
        sources.Count.ShouldBe(2);
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();

        using var stream = new MemoryStream();
        var emitted = output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Success.ShouldBeTrue(string.Join("\n", emitted.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        var context = assembly.GetType("Game.Context")!;
        var bossType = assembly.GetType("Game.Boss")!;
        dynamic boss = Activator.CreateInstance(bossType)!;
        boss.Speed = 7.0;
        bossType.GetProperty("Tint")!.SetValue(boss, Activator.CreateInstance(assembly.GetType("Game.Rgb")!));

        var document = (TokenDocument)context.GetMethod("ToDocument", [bossType])!.Invoke(null, [boss])!;
        var set = new TokenSet();
        set.AddLayer(document);
        dynamic read = Activator.CreateInstance(bossType)!;
        var result = (TokenMappingResult)context.GetMethod("Populate", [bossType, typeof(TokenSet), typeof(string)])!.Invoke(null, [read, set, string.Empty])!;

        result.Errors.ShouldBeEmpty();
        ((double)read.Speed).ShouldBe(7);
        ((byte)read.Tint.R).ShouldBe((byte)0);
    }

    [Fact]
    public void The_Unity_build_generates_what_the_default_build_generates_for_a_combined_context()
    {
        var expected = Run().Sources;
        var driver = CSharpGeneratorDriver.Create(
                [GeneratorHarness.UnityGenerator("AmberIndex.Generators.ObjectTokens.ObjectTokensGenerator"), GeneratorHarness.UnityGenerator("AmberIndex.Generators.TokenMapping.TokenMappingGenerator")],
                parseOptions: new CSharpParseOptions(LanguageVersion.CSharp9))
            .RunGenerators(GeneratorHarness.Compilation(Models), TestContext.Current.CancellationToken);

        driver.GetRunResult().Results.SelectMany(r => r.GeneratedSources).ToDictionary(s => s.HintName, s => s.SourceText.ToString()).ShouldBe(expected, ignoreOrder: true);
    }

    private static (Dictionary<string, string> Sources, Compilation Output, ImmutableArray<Diagnostic> Diagnostics) Run()
    {
        var driver = CSharpGeneratorDriver.Create(
                [new ObjectTokensGenerator().AsSourceGenerator(), new TokenMappingGenerator().AsSourceGenerator()],
                parseOptions: new CSharpParseOptions(LanguageVersion.CSharp9))
            .RunGeneratorsAndUpdateCompilation(GeneratorHarness.Compilation(Models), out var output, out var diagnostics, TestContext.Current.CancellationToken);
        var sources = driver.GetRunResult().Results.SelectMany(r => r.GeneratedSources).ToDictionary(s => s.HintName, s => s.SourceText.ToString());
        return (sources, output, diagnostics);
    }
}

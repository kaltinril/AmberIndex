using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace AmberIndex.Generators.Tests;

/// <summary>Runs the typed-accessor generator in-process, as the compiler would, over token files given as additional files.</summary>
internal static class GeneratorHarness
{
    // The core and the base library, so emitted code can be compiled against the real TokenSet.
    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is var name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll"))
            .Select(path => MetadataReference.CreateFromFile(path)),
        MetadataReference.CreateFromFile(typeof(TokenSet).Assembly.Location),
    ];

    public static CSharpCompilation Compilation(params string[] sources) =>
        CSharpCompilation.Create(
            "Game",
            sources.Select(source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp9))),
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    public static GeneratorDriver Driver(IEnumerable<TokenFile> files, string? rootNamespace = "Game") =>
        CSharpGeneratorDriver.Create(
            [new TypedTokensGenerator().AsSourceGenerator()],
            files.Select(file => (AdditionalText)file),
            new CSharpParseOptions(LanguageVersion.CSharp9),
            new Options(files, rootNamespace),
            new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    public static AnalyzerConfigOptionsProvider OptionsFor(params TokenFile[] files) => new Options(files, "Game");

    /// <summary>Runs the generator once and returns each generated file by hint name, and the compilation with them added.</summary>
    public static (Dictionary<string, string> Sources, Compilation Output, ImmutableArray<Diagnostic> Diagnostics) Run(params TokenFile[] files)
    {
        var driver = Driver(files).RunGeneratorsAndUpdateCompilation(Compilation(), out var output, out var diagnostics);
        var sources = driver.GetRunResult().Results.Single().GeneratedSources.ToDictionary(s => s.HintName, s => s.SourceText.ToString());
        return (sources, output, diagnostics);
    }

    /// <summary>A token file given to the compiler as an AdditionalFiles item, with its item metadata.</summary>
    internal sealed class TokenFile : AdditionalText
    {
        private readonly string text;

        public TokenFile(string path, string text, string? className = null, string? @namespace = null)
        {
            Path = path;
            this.text = text;
            ClassName = className;
            Namespace = @namespace;
        }

        public override string Path { get; }

        public string? ClassName { get; }

        public string? Namespace { get; }

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(IEnumerable<TokenFile> files, string? rootNamespace) : AnalyzerConfigOptionsProvider
    {
        private readonly Dictionary<string, Values> byPath = files.ToDictionary(
            f => f.Path,
            f => new Values(new Dictionary<string, string?>
            {
                ["build_metadata.AdditionalFiles.AmberIndexClassName"] = f.ClassName,
                ["build_metadata.AdditionalFiles.AmberIndexNamespace"] = f.Namespace,
            }));

        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(new Dictionary<string, string?> { ["build_property.RootNamespace"] = rootNamespace });

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => byPath.TryGetValue(textFile.Path, out var values) ? values : new Values([]);
    }

    private sealed class Values(Dictionary<string, string?> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            if (values.TryGetValue(key, out var found) && found is not null)
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }
}

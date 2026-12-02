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

    public static CSharpCompilation Compilation(params string[] sources) => Compilation(LanguageVersion.CSharp9, sources);

    /// <summary>A compilation of the consumer's sources at the given language version (C# 9, which Unity compiles, unless a test needs a newer feature).</summary>
    public static CSharpCompilation Compilation(LanguageVersion version, params string[] sources) =>
        CSharpCompilation.Create(
            "Game",
            sources.Select(source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(version))),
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

    /// <summary>A generator from the Unity build (Roslyn 3.8), loaded from its own folder as UnityBuildTests loads it.</summary>
    public static ISourceGenerator UnityGenerator(string typeName)
    {
        var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Release" : "Debug";
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AmberIndex.slnx")))
        {
            directory = directory.Parent;
        }

        var path = Path.Combine(directory!.FullName, "src", "AmberIndex.Generators", "bin", configuration, "roslyn3.8", "netstandard2.0", "AmberIndex.Generators.dll");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The Unity build of the generator is missing; build the generator project.", path);
        }

        var type = new UnityLoadContext(path).LoadFromAssemblyPath(path).GetType(typeName, throwOnError: true)!;
        return (ISourceGenerator)Activator.CreateInstance(type)!;
    }

    private sealed class UnityLoadContext(string path) : System.Runtime.Loader.AssemblyLoadContext(isCollectible: true)
    {
        private readonly string directory = Path.GetDirectoryName(path)!;

        protected override System.Reflection.Assembly? Load(System.Reflection.AssemblyName name)
        {
            var local = Path.Combine(directory, name.Name + ".dll");
            return name.Name is "AmberIndex.Generators" && File.Exists(local) ? LoadFromAssemblyPath(local) : null;
        }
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

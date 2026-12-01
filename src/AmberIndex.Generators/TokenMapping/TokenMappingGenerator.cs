using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AmberIndex.Generators.TokenMapping;

/// <summary>
/// Phase 06: generates, for every <c>partial</c> class marked <c>[TokenMappable(typeof(T))]</c> (a context), methods that
/// read a <c>T</c> from a token set (<c>Populate</c>, <c>Create</c>, <c>Bind</c>) through the core's <c>TokenScope</c> and
/// <c>TokenMappingCollector</c>, with no reflection (plan/done/phase-05-appendix/mapping-rules.md).
/// </summary>
#if ROSLYN38
[Generator]
public sealed class TokenMappingGenerator : ISourceGenerator
{
    /// <inheritdoc/>
    public void Initialize(GeneratorInitializationContext context)
    {
    }

    /// <inheritdoc/>
    public void Execute(GeneratorExecutionContext context)
    {
        var attribute = context.Compilation.GetTypeByMetadataName(TokenMappingAnalyzer.MappableAttribute);
        if (attribute is null)
        {
            return;
        }

        var done = new System.Collections.Generic.HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var tree in context.Compilation.SyntaxTrees)
        {
            var model = context.Compilation.GetSemanticModel(tree);
            foreach (var declaration in tree.GetRoot(context.CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (declaration.AttributeLists.Count == 0
                    || model.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol symbol
                    || !symbol.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute))
                    || !done.Add(symbol))
                {
                    continue;
                }

                MappingFileCheck.Finish(TokenMappingAnalyzer.Analyze(symbol, context.Compilation), context.AdditionalFiles, context.CancellationToken)
                    .Report(context.AddSource, context.ReportDiagnostic);
            }
        }
    }
#else
[Generator]
public sealed class TokenMappingGenerator : IIncrementalGenerator
{
    /// <summary>The tracking name of the file-check step, for tests of what a change re-runs.</summary>
    public const string FileCheckStep = "AmberIndex.TokenMapping.FileCheck";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
            TokenMappingAnalyzer.MappableAttribute,
            static (node, _) => node is ClassDeclarationSyntax,
            static (attributed, _) => TokenMappingAnalyzer.Analyze((INamedTypeSymbol)attributed.TargetSymbol, attributed.SemanticModel.Compilation));
        // Every stage compares by value (TokenMappingModel, MappingOutput), so an edit that leaves a context's mapping and its
        // token file as they were emits nothing again. Only the additional files some context names reach the file check,
        // so a change to any other additional file re-runs nothing here; a token file is read only for a context that names it.
        var named = contexts.SelectMany(static (model, _) => model.Checks.Select(check => check.File)).Collect();
        var files = context.AdditionalTextsProvider
            .Combine(named)
            .Where(static pair => pair.Right.Any(file => MappingFileCheck.Names(pair.Left.Path, file)))
            .Select(static (pair, _) => pair.Left)
            .Collect();
        var outputs = contexts
            .Combine(files)
            .Select(static (pair, cancellationToken) => MappingFileCheck.Finish(pair.Left, pair.Right, cancellationToken))
            .WithTrackingName(FileCheckStep);
        context.RegisterSourceOutput(outputs, static (output, result) => result.Report(output.AddSource, output.ReportDiagnostic));
    }
#endif
}

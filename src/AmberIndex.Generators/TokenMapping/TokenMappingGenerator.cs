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
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
            TokenMappingAnalyzer.MappableAttribute,
            static (node, _) => node is ClassDeclarationSyntax,
            static (attributed, _) => TokenMappingAnalyzer.Analyze((INamedTypeSymbol)attributed.TargetSymbol, attributed.SemanticModel.Compilation));
        // Every stage compares by value (TokenMappingModel, MappingOutput), so an edit that leaves a context's mapping and its
        // token file as they were emits nothing again; a token file is read only for a context that names it.
        var outputs = contexts
            .Combine(context.AdditionalTextsProvider.Collect())
            .Select(static (pair, cancellationToken) => MappingFileCheck.Finish(pair.Left, pair.Right, cancellationToken));
        context.RegisterSourceOutput(outputs, static (output, result) => result.Report(output.AddSource, output.ReportDiagnostic));
    }
#endif
}

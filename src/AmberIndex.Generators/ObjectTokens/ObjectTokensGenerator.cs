using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AmberIndex.Generators.ObjectTokens;

/// <summary>
/// Phase 05: generates, for every <c>partial</c> class marked <c>[TokenSerializable(typeof(T))]</c> (a context), a
/// <c>ToDocument(T)</c> and an <c>Update(TokenDocument, T, ...)</c> method that write a <c>T</c> as tokens through the
/// core's <c>TokenDocumentBuilder</c>, with no reflection (plan/done/phase-05-appendix/mapping-rules.md).
/// </summary>
#if ROSLYN38
[Generator]
public sealed class ObjectTokensGenerator : ISourceGenerator
{
    /// <inheritdoc/>
    public void Initialize(GeneratorInitializationContext context)
    {
    }

    /// <inheritdoc/>
    public void Execute(GeneratorExecutionContext context)
    {
        var attribute = context.Compilation.GetTypeByMetadataName(ObjectTokensAnalyzer.SerializableAttribute);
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

                ObjectTokensAnalyzer.Analyze(symbol, context.Compilation).Report(context.AddSource, context.ReportDiagnostic);
            }
        }
    }
#else
[Generator]
public sealed class ObjectTokensGenerator : IIncrementalGenerator
{
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
            ObjectTokensAnalyzer.SerializableAttribute,
            static (node, _) => node is ClassDeclarationSyntax,
            static (attributed, _) => ObjectTokensAnalyzer.Analyze((INamedTypeSymbol)attributed.TargetSymbol, attributed.SemanticModel.Compilation));
        // The result compares by value (MappingOutput), so an edit that leaves it as it was emits nothing again.
        context.RegisterSourceOutput(contexts, static (output, result) => result.Report(output.AddSource, output.ReportDiagnostic));
    }
#endif
}

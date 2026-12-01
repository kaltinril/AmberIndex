using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AmberIndex.Generators.ObjectTokens;

/// <summary>
/// Phase 05: generates, for every <c>partial</c> class marked <c>[TokenSerializable(typeof(T))]</c> (a context), a
/// <c>ToDocument(T)</c> and an <c>Update(TokenDocument, T, ...)</c> method that write a <c>T</c> as tokens through the
/// core's <c>TokenDocumentBuilder</c>, with no reflection (plan/phase-05-appendix/mapping-rules.md).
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

                var result = ObjectTokensAnalyzer.Analyze(symbol, context.Compilation);
                foreach (var diagnostic in result.Diagnostics)
                {
                    context.ReportDiagnostic(diagnostic);
                }

                if (result.Source is { } source)
                {
                    context.AddSource(result.HintName, source);
                }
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
        context.RegisterSourceOutput(contexts, static (output, result) =>
        {
            foreach (var diagnostic in result.Diagnostics)
            {
                output.ReportDiagnostic(diagnostic);
            }

            if (result.Source is { } source)
            {
                output.AddSource(result.HintName, source);
            }
        });
    }
#endif
}

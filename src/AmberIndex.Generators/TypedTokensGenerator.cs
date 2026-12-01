using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AmberIndex.Generators;

/// <summary>
/// Generates typed accessors over handles (<c>GameTokens.Enemy.Speed</c>) for every token file given as an
/// <c>AdditionalFiles</c> item with <c>AmberIndexClassName</c> metadata, in the item's <c>AmberIndexNamespace</c> or the
/// project's root namespace.
/// </summary>
#if ROSLYN38
[Generator]
public sealed class TypedTokensGenerator : ISourceGenerator
{
    /// <inheritdoc/>
    public void Initialize(GeneratorInitializationContext context)
    {
    }

    /// <inheritdoc/>
    public void Execute(GeneratorExecutionContext context)
    {
        foreach (var additional in context.AdditionalFiles)
        {
            if (Request(additional, context.AnalyzerConfigOptions, context.CancellationToken) is { } request)
            {
                var file = TypedTokensEmitter.Emit(request.Path, request.Text, request.ClassName, request.Namespace);
                context.AddSource(file.HintName, file.Source);
                foreach (var diagnostic in file.Diagnostics)
                {
                    context.ReportDiagnostic(file.ToDiagnostic(diagnostic));
                }
            }
        }
    }
#else
[Generator]
public sealed class TypedTokensGenerator : IIncrementalGenerator
{
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Values compared by value all the way, so an unchanged file is not read again, and a change that leaves the source
        // and the diagnostics as they were emits nothing again.
        var files = context.AdditionalTextsProvider
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select((pair, cancellationToken) => Request(pair.Left, pair.Right, cancellationToken))
            .Where(request => request is not null)
            .Select((request, _) => TypedTokensEmitter.Emit(request!.Value.Path, request.Value.Text, request.Value.ClassName, request.Value.Namespace));
        context.RegisterSourceOutput(files, (output, file) =>
        {
            output.AddSource(file.HintName, file.Source);
            foreach (var diagnostic in file.Diagnostics)
            {
                output.ReportDiagnostic(file.ToDiagnostic(diagnostic));
            }
        });
    }
#endif

    // An opted-in token file: its path, text, class name and namespace; null for any other additional file.
    private static (string Path, string Text, string ClassName, string? Namespace)? Request(
        AdditionalText file, AnalyzerConfigOptionsProvider options, System.Threading.CancellationToken cancellationToken)
    {
        var metadata = options.GetOptions(file);
        if (!metadata.TryGetValue("build_metadata.AdditionalFiles.AmberIndexClassName", out var className) || string.IsNullOrWhiteSpace(className)
            || file.GetText(cancellationToken)?.ToString() is not { } text)
        {
            return null;
        }

        var @namespace = metadata.TryGetValue("build_metadata.AdditionalFiles.AmberIndexNamespace", out var given) && !string.IsNullOrWhiteSpace(given)
            ? given
            : options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var root) && !string.IsNullOrWhiteSpace(root) ? root : null;
        return (file.Path, text, className.Trim(), @namespace?.Trim());
    }
}

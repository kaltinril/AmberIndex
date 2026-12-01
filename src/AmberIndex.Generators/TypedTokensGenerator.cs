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
        foreach (var file in context.AdditionalFiles)
        {
            if (Request(file, context.AnalyzerConfigOptions, context.CancellationToken) is { } request)
            {
                var (hintName, source) = TypedTokensEmitter.Emit(request.Path, request.Text, request.ClassName, request.Namespace);
                context.AddSource(hintName, source);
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
        // Value tuples of strings all the way, so an unchanged file compares equal and is not read again.
        var files = context.AdditionalTextsProvider
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select((pair, cancellationToken) => Request(pair.Left, pair.Right, cancellationToken))
            .Where(request => request is not null)
            .Select((request, _) => TypedTokensEmitter.Emit(request!.Value.Path, request.Value.Text, request.Value.ClassName, request.Value.Namespace));
        context.RegisterSourceOutput(files, (output, file) => output.AddSource(file.HintName, file.Source));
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

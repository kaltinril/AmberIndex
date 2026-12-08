using System.Collections.Generic;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>
/// Resolution findings, one collector per layer: each finding's line and column count in the text of the layer it is in,
/// and its severity follows that layer's own mode.
/// </summary>
internal sealed class LayerErrors
{
    private readonly IReadOnlyList<ResolveLayer> layers;
    private readonly ErrorCollector[] collectors;

    public LayerErrors(IReadOnlyList<ResolveLayer> layers)
    {
        this.layers = layers;
        collectors = new ErrorCollector[layers.Count];
        for (var i = 0; i < collectors.Length; i++)
        {
            collectors[i] = new ErrorCollector(layers[i].Strict);
        }
    }

    public void Add(int layer, TokenErrorKind kind, int offset, object? path, string message) =>
        collectors[layer].Add(kind, offset, path, message);

    public void AddViolation(int layer, TokenErrorKind kind, int offset, object? path, string message) =>
        collectors[layer].AddViolation(kind, offset, path, message);

    /// <summary>Gets whether <paramref name="layer"/> was loaded with <see cref="TokenLoadOptions.Strict"/>.</summary>
    public bool IsStrict(int layer) => layers[layer].Strict;

    /// <summary>Returns each layer's findings, in source order.</summary>
    public TokenError[][] ToErrors()
    {
        var errors = new TokenError[collectors.Length][];
        for (var i = 0; i < errors.Length; i++)
        {
            var source = layers[i].Source;
            errors[i] = collectors[i].ToErrors(source, DocumentReader.BomLength(source));
        }

        return errors;
    }
}

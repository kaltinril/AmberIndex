using System.Collections.Generic;
using System.Diagnostics;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

/// <summary>
/// One token or group of a <see cref="TokenSet"/>, as its listing shows it: for a picker, a browser or an editor's tree.
/// </summary>
/// <remarks>
/// Taken from one state of the set: it does not change when the set does. Groups are listed as well as tokens, written
/// ones and those that exist only through <c>$extends</c>.
/// </remarks>
public sealed class TokenInfo
{
    // The resolved token or group the entry describes; its path is built from it on first read, so a listing does not copy
    // a long group name into every entry under it.
    private readonly object source;

    // source is the ResolvedToken or the EffectiveGroup the entry describes.
    internal TokenInfo(
        object source, string? type, TokenValueKind kind, string? description, bool isDeprecated,
        string? deprecationReason, RawTokenValue? extensions, int layerIndex, bool isInherited, bool isInError)
    {
        Debug.Assert(source is ResolvedToken or EffectiveGroup, "A listing entry describes a token or a group.");
        this.source = source;
        IsGroup = source is EffectiveGroup;
        Type = type;
        Kind = kind;
        Description = description;
        IsDeprecated = isDeprecated;
        DeprecationReason = deprecationReason;
        Extensions = extensions;
        LayerIndex = layerIndex;
        IsInherited = isInherited;
        IsInError = isInError;
    }

    /// <summary>Gets the dot path, such as <c>Enemy.Speed</c> or <c>color.accent.$root</c>.</summary>
    public string Path => source is ResolvedToken token ? token.Path : ((EffectiveGroup)source).Path;

    /// <summary>Gets whether this entry is a group rather than a token.</summary>
    public bool IsGroup { get; }

    /// <summary>
    /// Gets the token's type as written (spec 5.2.2: its own, its reference target's, or its nearest group's), or a
    /// group's own <c>$type</c> or the one it inherits through <c>$extends</c> (never one from a group above it); null when
    /// there is none, or when a token's type cannot be determined.
    /// </summary>
    public string? Type { get; }

    /// <summary>Gets what a token's value resolves to; <see cref="TokenValueKind.Raw"/> for a group.</summary>
    public TokenValueKind Kind { get; }

    /// <summary>Gets the <c>$description</c> (spec 5.2.1), or null when there is none.</summary>
    public string? Description { get; }

    /// <summary>Gets whether the token or group is deprecated, by its own <c>$deprecated</c> or a group's above it (spec 6.3.1).</summary>
    public bool IsDeprecated { get; }

    /// <summary>Gets the reason the deprecating <c>$deprecated</c> gives, or null for the boolean form or when not deprecated.</summary>
    public string? DeprecationReason { get; }

    /// <summary>Gets <c>$extensions</c> as written, never interpreted (spec 5.2.3), or null when there is none.</summary>
    public RawTokenValue? Extensions { get; }

    /// <summary>Gets the index in <see cref="TokenSet.Layers"/> of the document that defines it, written last.</summary>
    public int LayerIndex { get; }

    /// <summary>Gets whether it exists here only by inheritance through <c>$extends</c> (spec 6.4.2).</summary>
    public bool IsInherited { get; }

    /// <summary>
    /// Gets whether an entry of <see cref="TokenSet.Errors"/> with <see cref="TokenErrorSeverity.Error"/> names this token
    /// or group by its path; warnings never count. The same rule for tokens and groups: a token in error may still be read,
    /// through the last good value a previous state of the set gave it.
    /// </summary>
    public bool IsInError { get; }

    /// <summary>
    /// Gets the token's <c>$value</c> exactly as the file writes it, as opposed to the value it resolves to: for an alias,
    /// the alias text (<c>"{Enemy.Speed}"</c>), so an editor can show and change the reference itself. The text of the layer
    /// that defines the token; for a token inherited through <c>$extends</c>, the text of the token it copies. Null for a
    /// group and for a token whose value is a <c>$ref</c> pointer, whose target <see cref="ReferencedPath"/> gives.
    /// </summary>
    /// <remarks>Read from the source text when asked for, so a listing that never reads it costs nothing for it.</remarks>
    public RawTokenValue? WrittenValue =>
        source is ResolvedToken token && token.Node.ValueMember is { } value ? token.Node.Raw(value) : null;

    /// <summary>
    /// Gets the dot path a whole-value reference names, as written: an alias's (<c>"{Enemy.Speed}"</c> gives
    /// <c>Enemy.Speed</c>) or a <c>$ref</c> pointer's (<c>"#/Enemy/Speed"</c> and <c>"#/Enemy/Speed/$value"</c> give
    /// <c>Enemy.Speed</c>; for a pointer into a value, <c>"#/gap/$value/value"</c>, the token that holds that place,
    /// <c>gap</c>), so an editor can follow either kind of reference. Null for a group, a literal value, and a reference
    /// that cannot be read as a token path (malformed, or a pointer to metadata); a path that names nothing, or a group, is
    /// still given, and <see cref="TokenSet.Errors"/> reports it.
    /// </summary>
    /// <remarks>Read from the source text when asked for, as <see cref="WrittenValue"/> is.</remarks>
    public string? ReferencedPath
    {
        get
        {
            if (source is not ResolvedToken token)
            {
                return null;
            }

            var node = token.Node;
            if (node.Kind == NodeKind.Reference)
            {
                return node.RefMember is { Text: { } pointer } ? PointerPath(pointer) : null;
            }

            return node.ValueMember switch
            {
                { ValueKind: RawValueKind.String, Text: { } text } =>
                    AliasSyntax.Parse(text, out var target, out _) == CurlyReferenceKind.Reference ? target.Text : null,

                // A {"$ref"} object that is the whole $value stands for its target (matrix A07).
                { ValueKind: RawValueKind.Object } value when TokenResolver.TryReadRefObject(node.Bytes(value.ValueSpan), value.ValueSpan.Start, out var pointer, out _) =>
                    PointerPath(pointer),
                _ => null,
            };
        }
    }

    /// <summary>
    /// Returns the dot path of every token the token's written value names, each once, in source order: its whole-value
    /// alias or <c>$ref</c> (<see cref="ReferencedPath"/>), the aliases inside an object or array value at the positions its
    /// type reads one (a <c>border</c>'s <c>"color": "{brand.red}"</c>; any wholly braced string for a type kept as raw
    /// JSON), and every <c>{"$ref": "..."}</c> object inside it, a pointer into a value giving the token that holds that
    /// place. For a "used by" view; the paths are as written, so one may name nothing.
    /// </summary>
    /// <returns>The paths; empty for a group and a value that names no token.</returns>
    /// <remarks>Read from the source text on each call.</remarks>
    public IReadOnlyList<string> GetReferencedPaths()
    {
        if (source is not ResolvedToken token)
        {
            return [];
        }

        var node = token.Node;
        if (ReferencedPath is { } whole)
        {
            return [whole];
        }

        if (node.Kind == NodeKind.Reference || node.ValueMember is not { ValueKind: RawValueKind.Object or RawValueKind.Array } value)
        {
            return [];
        }

        var sites = new List<ReferenceText>();
        ValueAliases.CollectSites(node, value, token.Type, sites);
        sites.Sort((a, b) => a.Span.Start.CompareTo(b.Span.Start));
        var paths = new List<string>();
        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var site in sites)
        {
            var path = site.IsPointer
                ? PointerPath(site.Text)
                : AliasSyntax.Parse(site.Text, out var target, out _) == CurlyReferenceKind.Reference ? target.Text : null;
            if (path is not null && seen.Add(path))
            {
                paths.Add(path);
            }
        }

        return paths;
    }

    // The token a pointer names, or holds the place it points into; null for one that names metadata or is malformed.
    private static string? PointerPath(string pointer) =>
        JsonPointer.TryParse(pointer, out var segments, out _)
        && JsonPointer.ToTarget(segments) is { Kind: JsonPointerTargetKind.Node or JsonPointerTargetKind.Value } target
            ? target.Path.Text
            : null;
}

using AmberIndex.Resolving;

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
    // a long group name into every entry under it (T13.2.4).
    private readonly object source;

    internal TokenInfo(
        ResolvedToken token, string? type, TokenValueKind kind, string? description, bool isDeprecated,
        string? deprecationReason, RawTokenValue? extensions, int layerIndex, bool isInherited, bool isInError)
        : this((object)token, isGroup: false, type, kind, description, isDeprecated, deprecationReason, extensions, layerIndex, isInherited, isInError)
    {
    }

    internal TokenInfo(
        EffectiveGroup group, string? type, string? description, bool isDeprecated,
        string? deprecationReason, RawTokenValue? extensions, int layerIndex, bool isInherited, bool isInError)
        : this((object)group, isGroup: true, type, TokenValueKind.Raw, description, isDeprecated, deprecationReason, extensions, layerIndex, isInherited, isInError)
    {
    }

    private TokenInfo(
        object source, bool isGroup, string? type, TokenValueKind kind, string? description, bool isDeprecated,
        string? deprecationReason, RawTokenValue? extensions, int layerIndex, bool isInherited, bool isInError)
    {
        this.source = source;
        IsGroup = isGroup;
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
    /// group and for a token whose value is a <c>$ref</c> pointer.
    /// </summary>
    /// <remarks>Read from the source text when asked for, so a listing that never reads it costs nothing for it.</remarks>
    public RawTokenValue? WrittenValue =>
        source is ResolvedToken token && token.Node.ValueMember is { } value ? token.Node.Raw(value) : null;
}

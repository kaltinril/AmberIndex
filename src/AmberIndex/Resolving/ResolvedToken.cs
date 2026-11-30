using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>Where a token's type came from (spec 5.2.2; conformance matrix A05).</summary>
internal enum TypeSource
{
    /// <summary>No type could be determined.</summary>
    None,

    /// <summary>The token's own <c>$type</c>.</summary>
    Explicit,

    /// <summary>The resolved type of the token its whole-value reference names.</summary>
    Reference,

    /// <summary>The <c>$type</c> of the nearest group above the token.</summary>
    Group,
}

/// <summary>One token of a resolved document: its determined type and how it resolves.</summary>
internal sealed class ResolvedToken
{
    internal ResolvedToken(ObjectNode node)
    {
        Node = node;
    }

    /// <summary>Gets the token or reference object that defines this token.</summary>
    public ObjectNode Node { get; }

    public string Path => Node.Path;

    /// <summary>Gets the determined type as written, or null when none could be determined.</summary>
    public string? Type { get; internal set; }

    public TypeSource TypeSource { get; internal set; }

    /// <summary>
    /// Gets the <c>$type</c> member that supplies <see cref="Type"/> (for <see cref="TypeSource.Reference"/>, the one the
    /// alias target's type comes from), or null when there is none.
    /// </summary>
    public Member? TypeMember { get; internal set; }

    /// <summary>Gets the token the whole value aliases, or null when the value is not an alias or names no token.</summary>
    public ResolvedToken? Target { get; internal set; }

    /// <summary>Gets whether the token has no usable type or value.</summary>
    public bool IsBroken { get; internal set; }

    // The resolver's walk: 0 not visited, 1 on the current walk, 2 finished; and the position on the current walk.
    internal int Visit { get; set; }

    internal int WalkIndex { get; set; }

    // Whether the whole value is written as an alias that names no token, so the chain stops here broken.
    internal bool HasBrokenAlias { get; set; }
}

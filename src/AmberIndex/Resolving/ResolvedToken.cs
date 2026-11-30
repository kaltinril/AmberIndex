using System.Collections.Generic;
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

    /// <summary>
    /// Gets the token at the end of the alias chain, whose <c>$value</c> is this token's value (spec 7.2.2): the token
    /// itself when its value is not an alias; null when the token is broken.
    /// </summary>
    public ResolvedToken? ValueToken { get; internal set; }

    /// <summary>
    /// Gets the token whose own error this token's error comes from: itself when the error is its own, the first token
    /// of the cycle reached for a circular chain; null when the token is not broken.
    /// </summary>
    public ResolvedToken? BrokenBy { get; internal set; }

    /// <summary>Gets whether the token is part of a circular alias chain (spec 7.2.3).</summary>
    public bool IsInCycle { get; internal set; }

    /// <summary>
    /// Gets every curly-brace alias written in the token's <c>$value</c>: the whole value, or the sub-values of a
    /// composite value (matrix A18), in the order the composite's parser lists them. Recorded, never resolved.
    /// </summary>
    public IReadOnlyList<ReferenceSite> References { get; internal set; } = [];

    // The resolver's walk: 0 not visited, 1 on the current walk, 2 finished; and the position on the current walk.
    internal int Visit { get; set; }

    internal int WalkIndex { get; set; }

    // Whether the whole value is written as an alias that names no token, so the chain stops here broken.
    internal bool HasBrokenAlias { get; set; }

    // Whether that alias is malformed (spec 7.4.5), so it names no target at all.
    internal bool HasMalformedAlias { get; set; }

    // The message every token depending on this one reports, built once.
    internal string? DependentMessage { get; set; }
}

/// <summary>A curly-brace alias written inside a token's <c>$value</c> (object model section 1, <c>ReferenceSite</c>).</summary>
internal readonly struct ReferenceSite
{
    public ReferenceSite(TextSpan span, TokenPath target, string pointer)
    {
        Span = span;
        Target = target;
        Pointer = pointer;
    }

    /// <summary>Gets the alias string's span in the document's source, quotes included.</summary>
    public TextSpan Span { get; }

    /// <summary>Gets the path the alias names.</summary>
    public TokenPath Target { get; }

    /// <summary>Gets the JSON Pointer from the token's <c>$value</c> to the alias: <c>""</c> for the whole value, <c>/color</c>, <c>/0/color</c>.</summary>
    public string Pointer { get; }
}

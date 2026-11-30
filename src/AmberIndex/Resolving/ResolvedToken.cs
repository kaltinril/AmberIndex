using System.Collections.Generic;
using System.Threading;
using AmberIndex.Internal.Values;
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
    private string? path;

    internal ResolvedToken(ObjectNode node, EffectiveGroup group, string name)
    {
        Node = node;
        Group = group;
        Name = name;
    }

    /// <summary>
    /// Gets the written token or reference object that defines this token: its own, or for a token inherited through
    /// <c>$extends</c>, the one it is inherited from, whose text an edit would change (T02.6.2).
    /// </summary>
    public ObjectNode Node { get; }

    /// <summary>Gets the group of the merged view the token sits in.</summary>
    public EffectiveGroup Group { get; }

    public string Name { get; }

    /// <summary>Gets whether the token exists here only by inheritance (spec 6.4.2).</summary>
    public bool IsInherited => Node.Parent != Group.Local;

    /// <summary>Gets the dot path in the merged view, built on first use: a written token's own path, else its group's plus its name.</summary>
    public string Path
    {
        get
        {
            if (!IsInherited)
            {
                return Node.Path;
            }

            if (Volatile.Read(ref path) is { } built)
            {
                return built;
            }

            var groupPath = Group.Path;
            built = groupPath.Length == 0 ? Name : groupPath + "." + Name;
            Volatile.Write(ref path, built);
            return built;
        }
    }

    /// <summary>
    /// Returns the <c>$type</c> of the nearest group above the token in the merged view, after <c>$extends</c> (spec
    /// 6.7.3; matrix A12), and the written group it is on; nulls when none has one. The type the token takes when its
    /// value is a literal and it has no <c>$type</c> of its own.
    /// </summary>
    public (Member? Type, ObjectNode? Declarer) NearestGroupType()
    {
        for (var group = Group; group is not null; group = group.Parent)
        {
            if (group.TypeMember is { } type)
            {
                return (type, group.TypeDeclarer);
            }
        }

        return (null, null);
    }

    /// <summary>Gets the determined type as written, or null when none could be determined.</summary>
    public string? Type { get; internal set; }

    public TypeSource TypeSource { get; internal set; }

    /// <summary>
    /// Gets the <c>$type</c> member that supplies <see cref="Type"/> (for <see cref="TypeSource.Reference"/>, the one the
    /// alias target's type comes from), or null when there is none.
    /// </summary>
    public Member? TypeMember { get; internal set; }

    /// <summary>
    /// Gets the token the whole value's reference (an alias, or a <c>$ref</c> pointer) names, or holds the location it
    /// points into; null when the value is not a reference or names no token.
    /// </summary>
    public ResolvedToken? Target { get; internal set; }

    /// <summary>Gets whether the token has no usable type or value.</summary>
    public bool IsBroken { get; internal set; }

    /// <summary>
    /// Gets the token at the end of the reference chain, whose <c>$value</c> holds this token's value (spec 7.2.2): the
    /// token itself when its value is not a reference; null when the token is broken.
    /// </summary>
    public ResolvedToken? ValueToken { get; internal set; }

    /// <summary>
    /// Gets the token's value as written where it resolves: the <c>$value</c> of <see cref="ValueToken"/>, or a location
    /// inside it for a <c>$ref</c> into a value (spec 7.3), with <see cref="Type"/>; null when the token is broken.
    /// </summary>
    public RawTokenValue? Value { get; internal set; }

    /// <summary>
    /// Gets the token whose own error this token's error comes from: itself when the error is its own, the first token
    /// of the cycle reached for a circular chain; null when the token is not broken.
    /// </summary>
    public ResolvedToken? BrokenBy { get; internal set; }

    /// <summary>Gets whether the token is part of a circular reference chain (spec 7.2.3).</summary>
    public bool IsInCycle { get; internal set; }

    /// <summary>
    /// Gets every reference written in the token's value: a whole-value alias or <c>$ref</c>, or the references among the
    /// sub-values of a composite value (matrix A18), in the order the composite's parser lists them. Recorded for renames
    /// and "used by"; resolution follows them separately.
    /// </summary>
    public IReadOnlyList<ReferenceSite> References { get; internal set; } = [];

    // The resolver's walk: 0 not visited, 1 on the walk's stack, 2 finished; and the position on that stack.
    internal int Visit { get; set; }

    internal int WalkIndex { get; set; }

    // Whether the token's own reference fails (malformed, missing, not a token, another file), reported at the token, so
    // its chain stops here broken.
    internal bool HasBrokenReference { get; set; }

    // Whether that reference names no target at all (malformed braces or pointer syntax), so the token is typed like one
    // with a literal value (spec 5.2.2 takes a target's type only "if the token's value is a reference").
    internal bool HasMalformedReference { get; set; }

    // Whether the whole value is a reference to a whole token (an alias, or a pointer with nothing after the token or its
    // $value), whose type is then the token's type when it has none of its own (matrix A05).
    internal bool IsWholeReference { get; set; }

    // Where the token's own reference text starts, for the findings about it.
    internal int ReferenceAt { get; set; }

    // While resolving: the token whose value comes next, the pointer segments still to walk inside a value (the next one
    // on top), and where the walk is.
    internal ResolvedToken? Need { get; set; }

    internal Stack<string>? Remaining { get; set; }

    internal ValueLocation? Location { get; set; }

    // The message every token depending on this one reports, built once.
    internal string? DependentMessage { get; set; }
}

/// <summary>
/// Where a value is written: inside the <c>$value</c> of <see cref="Holder"/>, at <see cref="Pointer"/> from that value
/// (<c>""</c> for the whole value; member names and array indices joined with <c>/</c>, unescaped).
/// </summary>
internal sealed class ValueLocation
{
    public ValueLocation(ResolvedToken holder, TextSpan span, RawValueKind kind, string pointer)
    {
        Holder = holder;
        Span = span;
        Kind = kind;
        Pointer = pointer;
    }

    public ResolvedToken Holder { get; }

    public TextSpan Span { get; }

    public RawValueKind Kind { get; }

    public string Pointer { get; }
}

/// <summary>A reference written in a token's value: a curly-brace alias or a <c>$ref</c> pointer (object model section 1, <c>ReferenceSite</c>).</summary>
internal readonly struct ReferenceSite
{
    public ReferenceSite(TextSpan span, TokenPath target, string pointer, ValueReferenceSyntax syntax)
    {
        Span = span;
        Target = target;
        Pointer = pointer;
        Syntax = syntax;
    }

    /// <summary>Gets how the reference is written: a curly-brace alias, or a <c>$ref</c> pointer string.</summary>
    public ValueReferenceSyntax Syntax { get; }

    /// <summary>Gets the alias or pointer string's span in the document's source, quotes included.</summary>
    public TextSpan Span { get; }

    /// <summary>Gets the path of the token the reference names (for a pointer into a value, the token that holds it).</summary>
    public TokenPath Target { get; }

    /// <summary>Gets the JSON Pointer from the token's <c>$value</c> to the alias: <c>""</c> for the whole value, <c>/color</c>, <c>/0/color</c>.</summary>
    public string Pointer { get; }
}

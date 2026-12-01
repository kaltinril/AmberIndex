using System.Collections.Generic;
using System.Threading;
using AmberIndex.Internal;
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
internal sealed class ResolvedToken : Resolvable
{
    private string? path;

    internal ResolvedToken(ObjectNode node, int layer, EffectiveGroup group, string name)
    {
        Node = node;
        Layer = layer;
        Group = group;
        Name = name;
        IsInherited = group.Local?.Find(name)?.Token != node;
    }

    /// <summary>
    /// Gets the written token or reference object that defines this token: its own, or for a token inherited through
    /// <c>$extends</c>, the one it is inherited from, whose text an edit would change (T02.6.2).
    /// </summary>
    public ObjectNode Node { get; }

    /// <summary>Gets the layer whose document holds <see cref="Node"/>.</summary>
    public int Layer { get; }

    /// <summary>Gets the group of the merged view the token sits in.</summary>
    public EffectiveGroup Group { get; }

    public string Name { get; }

    /// <summary>Gets whether the token exists here only by inheritance (spec 6.4.2).</summary>
    public bool IsInherited { get; }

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
    public LayerMember? NearestGroupType()
    {
        for (var group = Group; group is not null; group = group.Parent)
        {
            if (group.Type is { } type)
            {
                return type;
            }
        }

        return null;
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

    /// <summary>Gets what the value resolves to: <see cref="TokenValueKind.Number"/> for a <c>number</c>, a typed kind for a type Phase 10 resolves, else raw.</summary>
    public TokenValueKind Kind { get; internal set; }

    /// <summary>Gets the resolved number when <see cref="Kind"/> is <see cref="TokenValueKind.Number"/>.</summary>
    public double Number { get; internal set; }

    /// <summary>
    /// Gets the resolved typed value, boxed once when the set resolves, for a typed <see cref="Kind"/> other than
    /// <see cref="TokenValueKind.Number"/> (a <see cref="TokenDimension"/> for <see cref="TokenValueKind.Dimension"/>);
    /// null otherwise.
    /// </summary>
    public object? Typed { get; internal set; }

    /// <summary>
    /// Gets whether the token's type has typed values but a Violation left this value raw (an unknown unit or color space,
    /// a pre-2025.10 string), so typed reads carry its last good value while the raw read returns this one.
    /// </summary>
    public bool KeptRaw { get; internal set; }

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

    // Whether the token's own reference fails (malformed, missing, not a token, another file), reported at the token, so
    // its chain stops here broken.
    internal bool HasBrokenReference { get; set; }

    // Whether that reference names no target at all (malformed braces or pointer syntax), so the token is typed like one
    // with a literal value (spec 5.2.2 takes a target's type only "if the token's value is a reference").
    internal bool HasMalformedReference { get; set; }

    // Whether the whole value is a reference to a whole token (an alias, or a pointer with nothing after the token or its
    // $value), whose type is then the token's type when it has none of its own (matrix A05).
    internal bool IsWholeReference { get; set; }

    // The length of an inherited copy's path, known without building it; 0 for a written token, whose path is written.
    internal int InheritedPathLength => IsInherited ? Group.PathLength + (Group.PathLength == 0 ? 0 : 1) + Name.Length : 0;

    // Whether a finding or message has already paid for building this token's path.
    internal bool PathCharged { get; set; }

    // Whether the token is to be finished, not only located, when its walk on the stack locates it.
    internal bool WantsFinish { get; set; }

    // Whether the finishing stage has checked the whole-value target for errors.
    internal bool TargetChecked { get; set; }

    // The {"$ref"} sites written inside the token's own value, checked for loops before the token finishes, and the next.
    internal List<ValueSite>? OwnSites { get; set; }

    internal int OwnSiteIndex { get; set; }

    // For a typed token whose value is a place in another token's value: the {"$ref"} sites written inside that place,
    // substituted into the typed value once resolved, and the next.
    internal List<ValueSite>? LocationSites { get; set; }

    internal int LocationSiteIndex { get; set; }

    // Whether the sites inside the arrays the value's sites stand for have been added to LocationSites.
    internal bool SitesExpanded { get; set; }

    // The TypeMismatch message every token whose reference names this one reports, built once.
    internal string? MismatchMessage { get; set; }

    // The composite sub-value aliases of this token's value by where they start, for a pointer walk landing on one.
    internal Dictionary<int, ReferenceSite>? CurlySites { get; set; }

    // The message every token depending on this one reports, built once.
    internal string? DependentMessage { get; set; }

    // A token set's value from the previous state, carried forward while this token is broken (object model section 6).
    internal GoodValue? LastGood { get; set; }

    // The value a read returns: the token's own, or, while it is broken, the last good value; null when it has neither.
    internal TokenValue? Good() =>
        !IsBroken ? new TokenValue(Kind, Number, Value!.Value)
        : LastGood is { } good ? new TokenValue(good.Kind, good.Number, good.Raw)
        : null;

    internal override string Describe => Path;

    // A copy of this literal number token with another number (T14.3.2), for a patched state: the same written token, type
    // and group, a new value read from the edited text. The original stays as it was, so the previous state is unchanged.
    internal ResolvedToken WithNumber(double number, RawTokenValue value)
    {
        var copy = new ResolvedToken(Node, Layer, Group, Name)
        {
            Type = Type,
            TypeSource = TypeSource,
            TypeMember = TypeMember,
            Kind = TokenValueKind.Number,
            Number = number,
            Value = value,
            References = References,
            Visit = Visit,
        };
        copy.ValueToken = copy;
        return copy;
    }
}

/// <summary>A resolved value a token set keeps for a token that a later state breaks: its last good value.</summary>
internal sealed class GoodValue
{
    public GoodValue(TokenValueKind kind, double number, object? typed, RawTokenValue raw)
    {
        Kind = kind;
        Number = number;
        Typed = typed;
        Raw = raw;
    }

    public TokenValueKind Kind { get; }

    public double Number { get; }

    public object? Typed { get; }

    public RawTokenValue Raw { get; }
}

/// <summary>Where a value is written: a span inside the <c>$value</c> of <see cref="Holder"/>.</summary>
internal sealed class ValueLocation
{
    public ValueLocation(ResolvedToken holder, TextSpan span, RawValueKind kind)
    {
        Holder = holder;
        Span = span;
        Kind = kind;
    }

    public ResolvedToken Holder { get; }

    public TextSpan Span { get; }

    public RawValueKind Kind { get; }
}

/// <summary>
/// What the reference walk keeps for a token or a value site while it resolves (object model section 3: tokens and the
/// references written inside values are the nodes of one reference graph).
/// </summary>
internal abstract class Resolvable
{
    // 0 not visited, 1 on the walk's stack, 2 finished; and the position on that stack.
    internal int Visit { get; set; }

    internal int WalkIndex { get; set; }

    // Where the reference text starts, for the findings about it.
    internal int ReferenceAt { get; set; }

    // While resolving: the token or site whose value comes next, the pointer segments to walk inside a value and the next
    // one's index, and where the walk is.
    internal Resolvable? Need { get; set; }

    // Whether the walk waits for Need to be finished (its errors known), not only located (its value's place known).
    internal bool NeedFinished { get; set; }

    internal IReadOnlyList<string>? Segments { get; set; }

    internal int Next { get; set; }

    internal ValueLocation? Location { get; set; }

    /// <summary>Gets how a cycle message names this node.</summary>
    internal abstract string Describe { get; }
}

/// <summary>
/// A reference written inside a value, met by a pointer walk: a <c>{"$ref"}</c> object anywhere (spec 7.3), or an alias
/// where a composite lets one stand (matrix A18). Resolved once, wherever it is met from, so a walk that comes back to it
/// is a cycle and a repeat visit costs nothing.
/// </summary>
internal sealed class ValueSite : Resolvable
{
    internal ValueSite(string text, bool isAlias, TokenPath aliasTarget, int at, ObjectNode holder, int layer)
    {
        Text = text;
        IsAlias = isAlias;
        AliasTarget = aliasTarget;
        ReferenceAt = at;
        Holder = holder;
        Layer = layer;
    }

    /// <summary>Gets the written token whose value holds this reference.</summary>
    public ObjectNode Holder { get; }

    /// <summary>Gets the layer whose document holds <see cref="Holder"/>.</summary>
    public int Layer { get; }

    /// <summary>Gets the pointer string, or the alias text.</summary>
    public string Text { get; }

    public bool IsAlias { get; }

    public TokenPath AliasTarget { get; }

    /// <summary>Gets why the site resolves to nothing, or null when it resolves or is still resolving.</summary>
    internal SiteFailure? Failure { get; set; }

    // Whether the site is part of a cycle, so the token whose value holds it is circular (matrix A26), and the cycle's message.
    internal bool InLoop { get; set; }

    internal string? LoopMessage { get; set; }

    internal override string Describe => "'" + Excerpt.Of(Text) + "'";
}

/// <summary>Why a value site resolves to nothing; each token whose walk meets it reports this at its own path.</summary>
internal sealed class SiteFailure
{
    private SiteFailure(TokenErrorKind kind, int layer, int at, string message, ResolvedToken? cause)
    {
        Kind = kind;
        Layer = layer;
        At = at;
        Message = message;
        Cause = cause;
    }

    public TokenErrorKind Kind { get; }

    /// <summary>Gets the layer whose text <see cref="At"/> counts in.</summary>
    public int Layer { get; }

    public int At { get; }

    public string Message { get; }

    /// <summary>Gets the broken token the site depends on, or null when the site's own reference fails.</summary>
    public ResolvedToken? Cause { get; }

    public static SiteFailure Own(TokenErrorKind kind, int layer, int at, string message) => new(kind, layer, at, message, null);

    public static SiteFailure DependsOn(ResolvedToken cause) => new(TokenErrorKind.DependsOnBrokenToken, 0, 0, string.Empty, cause);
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

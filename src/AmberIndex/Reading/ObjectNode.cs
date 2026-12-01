using System;
using System.Collections.Generic;
using System.Threading;

namespace AmberIndex.Reading;

/// <summary>What a JSON object in the document tree is (spec 5.1, 6.1; conformance matrix A07, A20).</summary>
internal enum NodeKind
{
    /// <summary>An object without <c>$value</c> that is not a reference object; the document root is always one.</summary>
    Group,

    /// <summary>An object with <c>$value</c>.</summary>
    Token,

    /// <summary>An object without <c>$value</c> whose <c>$ref</c> is a string: a token whose value is the pointer target.</summary>
    Reference,
}

/// <summary>A token's or group's own <c>$deprecated</c>, or the one it inherits (spec 5.2.4, 6.3.1).</summary>
internal readonly struct DeprecationInfo
{
    public DeprecationInfo(bool isDeprecated, string? reason, Member origin, string originPath)
    {
        IsDeprecated = isDeprecated;
        Reason = reason;
        Origin = origin;
        OriginPath = originPath;
    }

    public bool IsDeprecated { get; }

    /// <summary>Gets the reason given by the string form, or null for the boolean form.</summary>
    public string? Reason { get; }

    /// <summary>Gets the <c>$deprecated</c> member that decides, or null when no node on the way up has one.</summary>
    public Member? Origin { get; }

    /// <summary>Gets the path of the token or group whose <c>$deprecated</c> decides, or null when none does.</summary>
    public string? OriginPath { get; }
}

/// <summary>
/// A group, token or reference object: its members in source order, located by spans over the document's source
/// (object model section 1). The tree only indexes the source; it never holds a re-serialized copy.
/// </summary>
internal sealed class ObjectNode
{
    private readonly List<Member> members = [];
    private readonly Dictionary<string, Member> lastByName = new(StringComparer.Ordinal);
    private readonly byte[] source;

    // Built on first use and kept: a path repeats every ancestor's name, so building it for every node would copy a long
    // group name once per node under it (Phase 13, the long-name class). Only nodes something reports on, or looks up by
    // path, pay for theirs. Read and written through Volatile: readers on other threads may build it at once, and on a weak
    // memory model (Mono or IL2CPP on ARM) a plain write could publish the reference before the string's characters.
    private string? path;

    internal ObjectNode(byte[] source, ObjectNode? parent, Member? holder, int start)
    {
        this.source = source;
        Parent = parent;
        Holder = holder;
        Span = new TextSpan(start, 1);
    }

    public NodeKind Kind { get; internal set; }

    /// <summary>Gets the source the spans of this object and its members index.</summary>
    public byte[] Source => source;

    /// <summary>Gets the dot path: names joined with periods, the empty string for the document root.</summary>
    public string Path => Volatile.Read(ref path) ?? BuildPath();

    public ObjectNode? Parent { get; }

    /// <summary>Gets the member whose value this object is, or null for the document root.</summary>
    public Member? Holder { get; }

    /// <summary>Gets the object's span, from its opening brace to its closing brace.</summary>
    public TextSpan Span { get; internal set; }

    /// <summary>
    /// Gets the findings recorded while this object was open, its own included, as indexes into the document's
    /// <see cref="ErrorCollector"/>; set when the object closes.
    /// </summary>
    public (int Start, int End) Findings { get; internal set; }

    /// <summary>Gets every member in source order, duplicates included.</summary>
    public IReadOnlyList<Member> Members => members;

    /// <summary>
    /// Gets whether this object's own name keeps it from having a path: a name with <c>{</c>, <c>}</c> or <c>.</c>,
    /// the empty name, a name with an escaped unpaired surrogate, or a <c>$root</c> that is not a token.
    /// </summary>
    public bool HasUnaddressableName { get; internal set; }

    /// <summary>
    /// Gets whether a dot path reaches this object: its name is valid, it is the last occurrence of its name, and
    /// every object above it is an addressable group (children of a token are not listed, spec 6.1).
    /// </summary>
    public bool IsAddressable
    {
        get
        {
            for (var node = this; node is not null; node = node.Parent)
            {
                if (node.HasUnaddressableName || node.Holder?.SupersededBy is not null)
                {
                    return false;
                }

                if (node.Parent is { Kind: not NodeKind.Group })
                {
                    return false;
                }
            }

            return true;
        }
    }

    public Member? ValueMember => Kind == NodeKind.Token ? Find("$value") : null;

    public Member? TypeMember => Find("$type");

    public Member? DescriptionMember => Find("$description");

    public Member? DeprecatedMember => Find("$deprecated");

    public Member? ExtensionsMember => Find("$extensions");

    public Member? ExtendsMember => Kind == NodeKind.Group ? Find("$extends") : null;

    public Member? RefMember => Kind == NodeKind.Group ? null : Find("$ref");

    /// <summary>Gets the unescaped <c>$type</c> string, or null when absent, not a string or not decodable.</summary>
    public string? TypeText => TypeMember?.Text;

    /// <summary>Gets the unescaped <c>$description</c> string, or null when absent, not a string or not decodable.</summary>
    public string? Description => DescriptionMember?.Text;

    /// <summary>Gets the unescaped <c>$ref</c> string of a reference object or token, or null.</summary>
    public string? RefText => RefMember?.Text;

    /// <summary>Gets a token's <c>$value</c> as written, with no type yet; null for a group or reference object.</summary>
    public RawTokenValue? RawValue => ValueMember is { } value ? Raw(value) : null;

    /// <summary>Gets <c>$extensions</c> as written, whatever its JSON kind; null when absent.</summary>
    public RawTokenValue? Extensions => ExtensionsMember is { } extensions ? Raw(extensions) : null;

    /// <summary>Gets this object's own <c>$deprecated</c> when it is <c>true</c>, <c>false</c> or a string; default otherwise.</summary>
    public DeprecationInfo OwnDeprecation => DeprecatedMember is { } member
        ? member.ValueKind switch
        {
            RawValueKind.True => new DeprecationInfo(true, null, member, Path),
            RawValueKind.False => new DeprecationInfo(false, null, member, Path),
            RawValueKind.String => new DeprecationInfo(true, member.Text, member, Path),
            _ => default,
        }
        : default;

    /// <summary>
    /// Gets the deprecation that applies: the nearest valid <c>$deprecated</c> on this object or a group above it, so
    /// a group's flag cascades to its children and a child's own <c>false</c> overrides it (spec 6.3.1).
    /// </summary>
    public DeprecationInfo Deprecation
    {
        get
        {
            for (var node = this; node is not null; node = node.Parent)
            {
                var own = node.OwnDeprecation;
                if (own.Origin is not null)
                {
                    return own;
                }
            }

            return default;
        }
    }

    /// <summary>Returns the last member with this name, which reads use (D-07), or null.</summary>
    public Member? Find(string name) => lastByName.TryGetValue(name, out var member) ? member : null;

    /// <summary>Returns the group, token or reference object named <paramref name="name"/>, including <c>$root</c>, or null.</summary>
    public ObjectNode? FindChild(string name) =>
        Find(name) is { Node: { } node, Role: MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken }
            ? node
            : null;

    /// <summary>Adds a member in source order; returns the earlier member with the same key, if any.</summary>
    internal Member? Add(Member member)
    {
        members.Add(member);
        lastByName.TryGetValue(member.Key, out var earlier);
        lastByName[member.Key] = member;
        return earlier;
    }

    // Joins the names below the nearest ancestor whose path is built, iteratively, keeping each path built on the way.
    private string BuildPath()
    {
        var below = new List<ObjectNode>();
        var node = this;
        while (Volatile.Read(ref node.path) is null && node.Parent is not null)
        {
            below.Add(node);
            node = node.Parent;
        }

        var built = Volatile.Read(ref node.path) ?? string.Empty;
        if (node.Parent is null)
        {
            Volatile.Write(ref node.path, built);
        }

        for (var i = below.Count - 1; i >= 0; i--)
        {
            var name = below[i].Holder!.Name;
            built = built.Length == 0 ? name : built + "." + name;
            Volatile.Write(ref below[i].path, built);
        }

        return built;
    }

    internal RawTokenValue Raw(TextSpan span, RawValueKind kind, string? type) => new(source, span.Start, span.Length, kind, type);

    internal ReadOnlySpan<byte> Bytes(TextSpan span) => new(source, span.Start, span.Length);

    internal RawTokenValue Raw(Member member) =>
        new(source, member.ValueSpan.Start, member.ValueSpan.Length, member.ValueKind, type: null);
}

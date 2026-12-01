using System;
using System.Collections.Generic;
using System.Threading;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>
/// A group of the merged view (spec 6.4.2; object model section 1, "<c>$extends</c> merged view"): its own written group,
/// merged across layers, if any, plus the groups it inherits from, in precedence order. Its children are its own tokens
/// and groups in listing order, then the inherited ones it does not define itself (matrix A24).
/// </summary>
internal sealed class EffectiveGroup
{
    private readonly List<EffectiveEntry> children = [];
    private readonly NameTable<EffectiveEntry> byName = new();
    private string? path;

    internal EffectiveGroup(WrittenGroup? local, List<EffectiveGroup> bases, EffectiveGroup? parent, string name, bool listed)
    {
        Local = local;
        Bases = bases;
        Parent = parent;
        Name = name;
        Listed = listed;
        PathLength = parent is null ? 0 : parent.PathLength + (parent.PathLength == 0 ? 0 : 1) + name.Length;
    }

    /// <summary>Gets whether the group is in the document's merged view, not a standalone <c>$extends</c> target.</summary>
    public bool Listed { get; }

    /// <summary>Gets the length of <see cref="Path"/>, known without building it.</summary>
    public int PathLength { get; }

    /// <summary>Gets the written group at this place, merged across layers, or null for one that exists only by inheritance.</summary>
    public WrittenGroup? Local { get; }

    /// <summary>Gets the groups this one inherits from, the first winning (its own <c>$extends</c> target first).</summary>
    public List<EffectiveGroup> Bases { get; }

    /// <summary>Gets the group above this one in the merged view; null for the document root and a standalone target.</summary>
    public EffectiveGroup? Parent { get; }

    public string Name { get; }

    public bool IsMaterialized { get; internal set; }

    /// <summary>Gets the <c>$type</c> that applies here: the group's own, else the first one inherited (spec 6.4.2).</summary>
    public LayerMember? Type { get; internal set; }

    /// <summary>Gets the group's own <c>$description</c>, else the first one inherited.</summary>
    public LayerMember? Description { get; internal set; }

    /// <summary>Gets the group's own <c>$deprecated</c>, else the first one inherited.</summary>
    public LayerMember? Deprecated { get; internal set; }

    /// <summary>Gets the group's own <c>$extensions</c>, else the first one inherited.</summary>
    public LayerMember? Extensions { get; internal set; }

    public Member? TypeMember => Type?.Member;

    /// <summary>Gets the written group whose <c>$type</c> <see cref="TypeMember"/> is.</summary>
    public ObjectNode? TypeDeclarer => Type?.Node;

    /// <summary>Gets the layer that defines the group: its own latest, else that of the group it first inherits from.</summary>
    public int Layer => Local?.Layer ?? (Bases.Count > 0 ? Bases[0].Layer : 0);

    public IReadOnlyList<EffectiveEntry> Children => children;

    /// <summary>Gets the dot path in the merged view, built on first use (a written group's is its own path).</summary>
    public string Path
    {
        get
        {
            if (Local is not null)
            {
                return Local.Path;
            }

            if (Volatile.Read(ref path) is { } built)
            {
                return built;
            }

            var parentPath = Parent!.Path;
            built = parentPath.Length == 0 ? Name : parentPath + "." + Name;
            Volatile.Write(ref path, built);
            return built;
        }
    }

    public EffectiveEntry? Find(string name) => byName.Find(name);

    public EffectiveEntry? Find(ReadOnlySpan<char> name) => byName.Find(name);

    internal bool Contains(string name) => byName.Find(name) is not null;

    // A copy of this materialized group with one child replaced, for a patched state (T14.3.2); this group is unchanged.
    internal EffectiveGroup With(string name, EffectiveEntry replacement)
    {
        var copy = new EffectiveGroup(Local, Bases, Parent, Name, Listed)
        {
            IsMaterialized = IsMaterialized,
            Type = Type,
            Description = Description,
            Deprecated = Deprecated,
            Extensions = Extensions,
        };
        foreach (var child in children)
        {
            copy.Add(string.Equals(child.Name, name, StringComparison.Ordinal) ? replacement : child);
        }

        return copy;
    }

    internal void Add(EffectiveEntry entry)
    {
        children.Add(entry);
        byName.Set(entry.Name, entry);
    }
}

/// <summary>One child of an <see cref="EffectiveGroup"/>: a token, by the written token that defines it, or a group.</summary>
internal sealed class EffectiveEntry
{
    internal EffectiveEntry(string name, ObjectNode? tokenNode, int tokenLayer, EffectiveGroup? group)
    {
        Name = name;
        TokenNode = tokenNode;
        TokenLayer = tokenLayer;
        Group = group;
    }

    public string Name { get; }

    /// <summary>Gets the written token (or reference object) that defines this token; null for a group.</summary>
    public ObjectNode? TokenNode { get; }

    /// <summary>Gets the layer whose document holds <see cref="TokenNode"/>.</summary>
    public int TokenLayer { get; }

    public EffectiveGroup? Group { get; }

    /// <summary>Gets the resolved token at this place in the document's merged view; null in a standalone target.</summary>
    public ResolvedToken? Token { get; internal set; }
}

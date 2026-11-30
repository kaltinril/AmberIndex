using System.Collections.Generic;
using System.Threading;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>
/// A group of the merged view (spec 6.4.2; object model section 1, "<c>$extends</c> merged view"): its own written group,
/// if any, plus the groups it inherits from, in precedence order. Its children are its own tokens and groups in document
/// order, then the inherited ones it does not define itself (matrix A24).
/// </summary>
internal sealed class EffectiveGroup
{
    private readonly List<EffectiveEntry> children = [];
    private readonly Dictionary<string, EffectiveEntry> byName = new(System.StringComparer.Ordinal);
    private string? path;

    internal EffectiveGroup(ObjectNode? local, List<EffectiveGroup> bases, EffectiveGroup? parent, string name, bool listed)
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

    /// <summary>Gets the written group at this place, or null for a group that exists only by inheritance.</summary>
    public ObjectNode? Local { get; }

    /// <summary>Gets the groups this one inherits from, the first winning (its own <c>$extends</c> target first).</summary>
    public List<EffectiveGroup> Bases { get; }

    /// <summary>Gets the group above this one in the merged view; null for the document root and a standalone target.</summary>
    public EffectiveGroup? Parent { get; }

    public string Name { get; }

    public bool IsMaterialized { get; internal set; }

    /// <summary>Gets the <c>$type</c> that applies here: the group's own, else the first one inherited (spec 6.4.2).</summary>
    public Member? TypeMember { get; internal set; }

    /// <summary>Gets the written group whose <c>$type</c> <see cref="TypeMember"/> is.</summary>
    public ObjectNode? TypeDeclarer { get; internal set; }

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

    public EffectiveEntry? Find(string name) => byName.TryGetValue(name, out var entry) ? entry : null;

    internal bool Contains(string name) => byName.ContainsKey(name);

    internal void Add(EffectiveEntry entry)
    {
        children.Add(entry);
        byName.Add(entry.Name, entry);
    }
}

/// <summary>One child of an <see cref="EffectiveGroup"/>: a token, by the written token that defines it, or a group.</summary>
internal sealed class EffectiveEntry
{
    internal EffectiveEntry(string name, ObjectNode? tokenNode, EffectiveGroup? group)
    {
        Name = name;
        TokenNode = tokenNode;
        Group = group;
    }

    public string Name { get; }

    /// <summary>Gets the written token (or reference object) that defines this token; null for a group.</summary>
    public ObjectNode? TokenNode { get; }

    public EffectiveGroup? Group { get; }

    /// <summary>Gets the resolved token at this place in the document's merged view; null in a standalone target.</summary>
    public ResolvedToken? Token { get; internal set; }
}

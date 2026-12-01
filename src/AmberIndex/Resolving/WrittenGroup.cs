using System.Collections.Generic;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>One layer's document as resolution reads it: its bytes, its tree (null when it could not be read) and its mode.</summary>
internal readonly struct ResolveLayer
{
    public ResolveLayer(byte[] source, ObjectNode? root, bool strict, int maxAliasChainLength)
    {
        Source = source;
        Root = root;
        Strict = strict;
        MaxAliasChainLength = maxAliasChainLength;
    }

    /// <summary>The longest whole-value reference chain a token written in this layer resolves through.</summary>
    public int MaxAliasChainLength { get; }

    public byte[] Source { get; }

    public ObjectNode? Root { get; }

    public bool Strict { get; }
}

/// <summary>A written member and the layer whose document holds it.</summary>
internal readonly struct LayerMember
{
    public LayerMember(Member member, ObjectNode node, int layer)
    {
        Member = member;
        Node = node;
        Layer = layer;
    }

    public Member Member { get; }

    /// <summary>Gets the written token or group the member belongs to.</summary>
    public ObjectNode Node { get; }

    public int Layer { get; }
}

/// <summary>
/// A group of the layers' written trees merged by path, as the DTCG Resolver Module 2025.10 merges sources (§6.2; D-05):
/// the most recent occurrence wins. Groups merge by path, a later token at a path replaces whatever was there whole
/// (question 14), new paths are added, and each group property is the one the latest layer writing it sets (question
/// 14). <c>$extends</c> and references then resolve over this merged tree (§6.3; question 25).
/// </summary>
internal sealed class WrittenGroup
{
    private readonly List<(ObjectNode Node, int Layer)> nodes = [];
    private readonly List<WrittenChild> children = [];
    private readonly NameTable<WrittenChild> byName = new();

    private WrittenGroup(WrittenGroup? parent, string name)
    {
        Parent = parent;
        Name = name;
    }

    public WrittenGroup? Parent { get; }

    public string Name { get; }

    /// <summary>Gets the written group at this path in each layer that has one, in layer order.</summary>
    public IReadOnlyList<(ObjectNode Node, int Layer)> Nodes => nodes;

    /// <summary>Gets the children in listing order: the first layer's in document order, then each later layer's new ones.</summary>
    public IReadOnlyList<WrittenChild> Children => children;

    public LayerMember? Type { get; private set; }

    public LayerMember? Description { get; private set; }

    public LayerMember? Deprecated { get; private set; }

    public LayerMember? Extensions { get; private set; }

    public LayerMember? Extends { get; private set; }

    /// <summary>Gets the written group of the latest layer at this path.</summary>
    public ObjectNode Last => nodes[nodes.Count - 1].Node;

    /// <summary>Gets the latest layer writing this group.</summary>
    public int Layer => nodes[nodes.Count - 1].Layer;

    public string Path => Last.Path;

    public WrittenChild? Find(string name) => byName.Find(name);

    public WrittenChild? Find(System.ReadOnlySpan<char> name) => byName.Find(name);

    /// <summary>Gets whether some layer writes a member of that name here that is not a token or group (other data).</summary>
    public bool HasData(string name)
    {
        foreach (var (node, _) in nodes)
        {
            if (node.Find(name) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Merges the layers' trees, in order; null when no layer could be read.</summary>
    public static WrittenGroup? Merge(IReadOnlyList<ResolveLayer> layers)
    {
        WrittenGroup? root = null;
        var open = new List<(WrittenGroup Target, ObjectNode Source, int Layer)>();
        for (var layer = 0; layer < layers.Count; layer++)
        {
            if (layers[layer].Root is not { } source)
            {
                continue;
            }

            root ??= new WrittenGroup(null, string.Empty);
            open.Add((root, source, layer));
            while (open.Count > 0)
            {
                var (target, group, index) = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                target.Take(group, index);
                foreach (var member in group.Members)
                {
                    if (!IsChild(member))
                    {
                        continue;
                    }

                    var child = member.Node!;
                    if (child.Kind == NodeKind.Group)
                    {
                        var existing = target.Find(member.Name)?.Group;
                        var merged = existing ?? new WrittenGroup(target, member.Name);
                        target.Put(new WrittenChild(member.Name, merged, null, index));
                        open.Add((merged, child, index));
                    }
                    else
                    {
                        target.Put(new WrittenChild(member.Name, null, child, index));
                    }
                }
            }
        }

        return root;
    }

    // A token, group or $root child a path reaches: the last of its name, an addressable name.
    internal static bool IsChild(Member member) =>
        member.SupersededBy is null
        && member.Node is { HasUnaddressableName: false }
        && member.Role is MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken;

    // A later layer's group at this path: its properties replace the earlier ones, one by one.
    private void Take(ObjectNode node, int layer)
    {
        nodes.Add((node, layer));
        Type = Latest(node.TypeMember, node, layer) ?? Type;
        Description = Latest(node.DescriptionMember, node, layer) ?? Description;
        Deprecated = Latest(node.DeprecatedMember, node, layer) ?? Deprecated;
        Extensions = Latest(node.ExtensionsMember, node, layer) ?? Extensions;
        Extends = Latest(node.ExtendsMember, node, layer) ?? Extends;
    }

    private static LayerMember? Latest(Member? member, ObjectNode node, int layer) =>
        member is null ? null : new LayerMember(member, node, layer);

    // The most recent occurrence wins: a child replaces the one at its name in place, so the listing keeps the first
    // layer's order; a new name is added at the end.
    private void Put(WrittenChild child)
    {
        if (byName.Find(child.Name) is { } existing)
        {
            child.Index = existing.Index;
            children[child.Index] = child;
        }
        else
        {
            child.Index = children.Count;
            children.Add(child);
        }

        byName.Set(child.Name, child);
    }
}

/// <summary>One child of a <see cref="WrittenGroup"/>: a merged group, or the latest layer's token.</summary>
internal sealed class WrittenChild
{
    public WrittenChild(string name, WrittenGroup? group, ObjectNode? token, int layer)
    {
        Name = name;
        Group = group;
        Token = token;
        Layer = layer;
    }

    public string Name { get; }

    public WrittenGroup? Group { get; }

    public ObjectNode? Token { get; }

    /// <summary>Gets the layer of the token, or the latest layer writing the group.</summary>
    public int Layer { get; }

    // The child's place in its group's listing order.
    internal int Index { get; set; }
}

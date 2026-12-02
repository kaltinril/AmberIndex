using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AmberIndex.Internal;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>
/// Builds the merged view of <c>$extends</c> (spec 6.4; conformance matrix A10 to A14): each written group's target, the
/// inheritance cycles, and the effective groups, each one's children materialized once, its bases first, by an explicit
/// stack, so no recursion depends on the input.
/// </summary>
/// <remarks>
/// <para>
/// A target is a written group, looked up by its written path, and contributes its standalone content: its own members
/// with its own <c>$extends</c> and those inside it applied, not what it inherits through an ancestor's <c>$extends</c>.
/// So a group depends only on its target and on the groups it contains, the graph matrix A14 checks for cycles, and a
/// cycle-free graph always merges in finite steps.
/// </para>
/// <para>
/// A merge can still grow much faster than the file: groups that extend groups that each hold extending groups double the
/// result at every level. The inherited entries it may add are capped in proportion to the file, and the first
/// one past the cap stops inheriting and is reported once.
/// </para>
/// </remarks>
internal sealed class ExtendsMerge
{
    // The cap on what inheriting adds: tokens and groups, a fixed allowance plus this many for every written token and
    // group, so a file of n entries merges to about 64n, room for many variants of one base group, and no more however the
    // groups nest. Inherited copies' paths cost nothing here: they are built on demand, and the resolver limits the ones
    // its findings build.
    private const long InheritedAllowance = 65_536;
    private const long InheritedPerWritten = 64;

    // A cycle's message names this many of its groups, then how many more.
    private const int CycleNamesShown = 10;

    private readonly WrittenGroup root;
    private readonly LayerErrors errors;
    private readonly Dictionary<WrittenGroup, WrittenGroup> targets = [];
    private readonly Dictionary<WrittenGroup, EffectiveGroup> standalone = [];
    private readonly List<EffectiveGroup> pending = [];
    private readonly List<(WrittenGroup Group, TokenPath Path, LayerMember At)> missing = [];
    private long remaining;
    private long limit;
    private bool exceeded;

    private ExtendsMerge(WrittenGroup root, LayerErrors errors)
    {
        this.root = root;
        this.errors = errors;
    }

    /// <summary>Resolves every <c>$extends</c>, reports what fails, and returns the merge with its root group.</summary>
    public static ExtendsMerge Prepare(WrittenGroup root, LayerErrors errors, out EffectiveGroup top)
    {
        var merge = new ExtendsMerge(root, errors);
        var groups = merge.WrittenGroups(out var written);
        merge.limit = InheritedAllowance + (InheritedPerWritten * written);
        merge.remaining = merge.limit;
        foreach (var group in groups)
        {
            merge.ResolveTarget(group);
        }

        // Only an $extends can close a cycle: the groups alone, by containment, form a tree.
        if (merge.targets.Count > 0)
        {
            merge.BreakCycles(groups);
        }

        top = new EffectiveGroup(root, merge.BasesOf(root, [], string.Empty), parent: null, string.Empty);
        return merge;
    }

    /// <summary>Builds the children of <paramref name="group"/>, after those of every group it inherits from.</summary>
    public void Materialize(EffectiveGroup group)
    {
        pending.Clear();
        pending.Add(group);
        while (pending.Count > 0)
        {
            var top = pending[pending.Count - 1];
            if (top.IsMaterialized)
            {
                pending.RemoveAt(pending.Count - 1);
                continue;
            }

            EffectiveGroup? waiting = null;
            foreach (var basis in top.Bases)
            {
                if (!basis.IsMaterialized)
                {
                    waiting = basis;
                    break;
                }
            }

            if (waiting is not null)
            {
                pending.Add(waiting);
                continue;
            }

            MaterializeOne(top);
            pending.RemoveAt(pending.Count - 1);
        }
    }

    private void MaterializeOne(EffectiveGroup group)
    {
        group.IsMaterialized = true;
        group.Type = Inherit(group.Local?.Type, group, g => g.Type);
        group.Description = Inherit(group.Local?.Description, group, g => g.Description);
        group.Deprecated = Inherit(group.Local?.Deprecated, group, g => g.Deprecated);
        group.Extensions = Inherit(group.Local?.Extensions, group, g => g.Extensions);

        if (group.Local is { } local)
        {
            foreach (var child in local.Children)
            {
                group.Add(child.Group is { } written
                    ? new EffectiveEntry(child.Name, null, 0, new EffectiveGroup(written, BasesOf(written, group.Bases, child.Name), group, child.Name))
                    : new EffectiveEntry(child.Name, child.Token, child.Layer, null));
            }
        }

        for (var b = 0; b < group.Bases.Count; b++)
        {
            foreach (var entry in group.Bases[b].Children)
            {
                if (group.Contains(entry.Name))
                {
                    continue;
                }

                if (!Spend())
                {
                    return;
                }

                if (entry.Group is { } inherited)
                {
                    // Spec 6.4.3: a nested group merges by path with the same group in every later base.
                    var bases = new List<EffectiveGroup> { inherited };
                    for (var later = b + 1; later < group.Bases.Count; later++)
                    {
                        if (group.Bases[later].Find(entry.Name)?.Group is { } same)
                        {
                            bases.Add(same);
                        }
                    }

                    group.Add(new EffectiveEntry(entry.Name, null, 0, new EffectiveGroup(null, bases, group, entry.Name)));
                }
                else
                {
                    group.Add(new EffectiveEntry(entry.Name, entry.TokenNode, entry.TokenLayer, null));
                }
            }
        }
    }

    // A group property: the group's own, merged across layers, else the first one a base has (spec 6.4.2).
    private static LayerMember? Inherit(LayerMember? own, EffectiveGroup group, Func<EffectiveGroup, LayerMember?> property)
    {
        if (own is not null)
        {
            return own;
        }

        foreach (var basis in group.Bases)
        {
            if (property(basis) is { } inherited)
            {
                return inherited;
            }
        }

        return null;
    }

    // A written group's bases: its own target's standalone content first, then the same-named group of each base of the
    // group around it (spec 6.4.3, nested groups merge by path).
    private List<EffectiveGroup> BasesOf(WrittenGroup local, List<EffectiveGroup> parentBases, string name)
    {
        var bases = new List<EffectiveGroup>();
        if (targets.TryGetValue(local, out var target))
        {
            bases.Add(Standalone(target));
        }

        foreach (var basis in parentBases)
        {
            if (basis.Find(name)?.Group is { } same)
            {
                bases.Add(same);
            }
        }

        return bases;
    }

    // A target's standalone content, built once per written group. A chain of targets is built from its far end, without
    // recursion.
    private EffectiveGroup Standalone(WrittenGroup group)
    {
        if (standalone.TryGetValue(group, out var built))
        {
            return built;
        }

        var chain = new List<WrittenGroup>();
        for (var node = group; node is not null && !standalone.ContainsKey(node); node = targets.TryGetValue(node, out var next) ? next : null)
        {
            chain.Add(node);
        }

        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var node = chain[i];
            var bases = targets.TryGetValue(node, out var next) ? new List<EffectiveGroup> { standalone[next] } : [];
            standalone[node] = new EffectiveGroup(node, bases, parent: null, node.Name);
        }

        return standalone[group];
    }

    private bool Spend()
    {
        if (exceeded)
        {
            return false;
        }

        if (--remaining >= 0)
        {
            return true;
        }

        exceeded = true;
        errors.Add(root.Layer, TokenErrorKind.ExtendsTooLarge, root.Last.Span.Start, null,
            "The $extends in this document would merge more than " + limit.ToString(CultureInfo.InvariantCulture)
            + " inherited tokens and groups, so inheriting stopped there and some inherited paths are missing (groups that extend groups holding extending groups multiply the merge at every level).");
        return false;
    }

    /// <summary>
    /// Reports, once, that findings at inherited tokens would build more path text than the file allows; the merge itself
    /// may be within its cap. Nothing more is reported when the merge already stopped at its cap.
    /// </summary>
    public void ReportPathLimit()
    {
        if (exceeded)
        {
            return;
        }

        exceeded = true;
        errors.Add(root.Layer, TokenErrorKind.ExtendsTooLarge, root.Last.Span.Start, null,
            "Problems at tokens inherited through $extends would name more path text than the file allows (every inherited copy has its own path, and a long group name above many copies multiplies it), so problems at further inherited paths are not listed; each one's defining token, where it is written, is still checked.");
    }

    // Every group of the merged written tree, in document order, and how many tokens and groups it holds.
    private List<WrittenGroup> WrittenGroups(out long written)
    {
        var groups = new List<WrittenGroup> { root };
        written = 1;
        var open = new List<(WrittenGroup Group, int Next)> { (root, 0) };
        while (open.Count > 0)
        {
            var (group, next) = open[open.Count - 1];
            if (next == group.Children.Count)
            {
                open.RemoveAt(open.Count - 1);
                continue;
            }

            open[open.Count - 1] = (group, next + 1);
            written++;
            if (group.Children[next].Group is { } child)
            {
                groups.Add(child);
                open.Add((child, 0));
            }
        }

        return groups;
    }

    // Matrix A10: a curly-brace group path, or a same-document pointer string; anything that is not wholly in braces is read
    // as a pointer. A non-string $extends is reported at load.
    private void ResolveTarget(WrittenGroup group)
    {
        if (group.Extends is not { Member: { ValueKind: RawValueKind.String, Text: { } text } } extends)
        {
            return;
        }

        var at = extends;
        switch (AliasSyntax.Parse(text, out var path, out _))
        {
            case CurlyReferenceKind.Reference:
                Target(group, Lookup(path), at, path);
                return;
            case CurlyReferenceKind.Invalid:
                Add(at, TokenErrorKind.InvalidAliasSyntax, group,
                    "This group's $extends is written in braces but is not a valid group path (spec 6.4.5); the group inherits nothing.");
                return;
        }

        if (!JsonPointer.TryParse(text, out var segments, out var syntax))
        {
            if (syntax == PathSyntaxError.ExternalReference)
            {
                // Matrix A10 reads a string not wholly in braces as a pointer; a plain dot path most likely lost its braces.
                var hint = TokenPath.TryParse(text, out _) ? $" To name the group, write it in braces: {{{Excerpt.Of(text)}}}." : string.Empty;
                Add(at, TokenErrorKind.ExternalReference, group,
                    $"This group's $extends names another file or a URL; only {{group.path}} and same-document pointers (#/...) are read, and nothing is ever opened (spec 6.4.5).{hint}");
            }
            else
            {
                Add(at, TokenErrorKind.InvalidPointer, group,
                    "This group's $extends is not a valid JSON Pointer: it must start with #/, and ~ may only be followed by 0 or 1 (RFC 6901; spec 6.4.5).");
            }

            return;
        }

        var pointer = JsonPointer.ToTarget(segments);
        switch (pointer.Kind)
        {
            case JsonPointerTargetKind.Node:
                Target(group, Lookup(pointer.Path), at, pointer.Path);
                return;
            case JsonPointerTargetKind.Value or JsonPointerTargetKind.Metadata:
                // A pointer into a token's value or to a property is never a group.
                NotGroup(group, at);
                return;
            default:
                // Walk what a path can spell: reaching a token is "not a group", anything else is missing (object model 3).
                if (!string.IsNullOrEmpty(pointer.Prefix.Text) && Lookup(pointer.Prefix) is { Token: not null })
                {
                    NotGroup(group, at);
                }
                else
                {
                    Target(group, null, at, default);
                }

                return;
        }
    }

    private void Target(WrittenGroup group, WrittenChild? found, LayerMember at, TokenPath path)
    {
        if (found is null)
        {
            // Reported once the merged view exists, which says whether the path exists only by inheritance.
            missing.Add((group, path, at));
        }
        else if (found.Group is { } target)
        {
            targets[group] = target;
        }
        else
        {
            NotGroup(group, at);
        }
    }

    private void Add(LayerMember at, TokenErrorKind kind, WrittenGroup group, string message) =>
        errors.Add(at.Layer, kind, at.Member.ValueSpan.Start, group.Last, message);

    private void NotGroup(WrittenGroup group, LayerMember at) =>
        Add(at, TokenErrorKind.ExtendsTargetNotGroup, group,
            "This group's $extends names a token or a token's property, not a group (spec 6.4); the group inherits nothing.");

    /// <summary>
    /// Reports each <c>$extends</c> that names no written group, once the merged view <paramref name="top"/> is built, so
    /// a path that exists only by inheritance is named as such: a target is a written group.
    /// </summary>
    public void ReportMissingTargets(EffectiveGroup top)
    {
        foreach (var (group, path, at) in missing)
        {
            var inherited = !string.IsNullOrEmpty(path.Text) && TokenResolver.Navigate(top, path)?.Group is not null;
            Add(at, TokenErrorKind.MissingExtendsTarget, group, inherited
                ? "This group's $extends names a group that exists only by inheritance; a target must be a group written in the file (spec 6.4.6). The group inherits nothing."
                : "This group's $extends names no group (spec 6.4.6); the group inherits nothing.");
        }
    }

    // What the merged written tree has at a path, by name; a missing name or a path through a token finds nothing.
    private WrittenChild? Lookup(TokenPath path)
    {
        var group = root;
        WrittenChild? found = null;
        foreach (var segment in path.Segments)
        {
            if (group is null)
            {
                return null;
            }

            found = group.Find(segment);
            if (found is null)
            {
                return null;
            }

            group = found.Group;
        }

        return found;
    }

    // Matrix A14: a group depends on its target and on the groups it contains. Every group in a cycle of that graph is
    // reported and its $extends ignored, so the merge always ends. Tarjan's algorithm, with an explicit stack.
    private void BreakCycles(List<WrittenGroup> groups)
    {
        var ids = new Dictionary<WrittenGroup, int>(groups.Count);
        for (var i = 0; i < groups.Count; i++)
        {
            ids[groups[i]] = i;
        }

        var edges = new List<int>[groups.Count];
        for (var i = 0; i < groups.Count; i++)
        {
            var list = edges[i] = [];
            foreach (var child in groups[i].Children)
            {
                if (child.Group is { } group)
                {
                    list.Add(ids[group]);
                }
            }

            if (targets.TryGetValue(groups[i], out var target))
            {
                list.Add(ids[target]);
            }
        }

        var index = new int[groups.Count];
        var low = new int[groups.Count];
        var onStack = new bool[groups.Count];
        for (var i = 0; i < index.Length; i++)
        {
            index[i] = -1;
        }

        var stack = new List<int>();
        var calls = new List<(int Node, int Edge)>();
        var counter = 0;
        for (var start = 0; start < groups.Count; start++)
        {
            if (index[start] >= 0)
            {
                continue;
            }

            Enter(start);
            while (calls.Count > 0)
            {
                var (v, edge) = calls[calls.Count - 1];
                if (edge < edges[v].Count)
                {
                    calls[calls.Count - 1] = (v, edge + 1);
                    var w = edges[v][edge];
                    if (index[w] < 0)
                    {
                        Enter(w);
                    }
                    else if (onStack[w])
                    {
                        low[v] = Math.Min(low[v], index[w]);
                    }

                    continue;
                }

                calls.RemoveAt(calls.Count - 1);
                if (calls.Count > 0)
                {
                    var u = calls[calls.Count - 1].Node;
                    low[u] = Math.Min(low[u], low[v]);
                }

                if (low[v] == index[v])
                {
                    var component = new List<WrittenGroup>();
                    int w;
                    do
                    {
                        w = stack[stack.Count - 1];
                        stack.RemoveAt(stack.Count - 1);
                        onStack[w] = false;
                        component.Add(groups[w]);
                    }
                    while (w != v);

                    if (component.Count > 1 || (targets.TryGetValue(groups[v], out var self) && self == groups[v]))
                    {
                        ReportCycle(component, ids);
                    }
                }
            }
        }

        void Enter(int node)
        {
            index[node] = low[node] = counter++;
            stack.Add(node);
            onStack[node] = true;
            calls.Add((node, 0));
        }
    }

    private void ReportCycle(List<WrittenGroup> component, Dictionary<WrittenGroup, int> ids)
    {
        component.Sort((a, b) => ids[a].CompareTo(ids[b]));
        var names = new StringBuilder("The groups ");
        for (var i = 0; i < component.Count && i < CycleNamesShown; i++)
        {
            names.Append(i == 0 ? string.Empty : ", ").Append('\'').Append(component[i].Path).Append('\'');
        }

        if (component.Count > CycleNamesShown)
        {
            names.Append(" and ").Append((component.Count - CycleNamesShown).ToString(CultureInfo.InvariantCulture)).Append(" more");
        }

        var message = names.Append(" inherit from each other in a circle, through $extends and the groups that contain them (spec 6.4.4); each $extends that closes it is ignored.").ToString();
        var members = new HashSet<WrittenGroup>(component);
        foreach (var group in component)
        {
            // Only a target inside the cycle closes it; a group in the cycle by containment keeps a target outside it, and
            // is reported at its name.
            if (targets.TryGetValue(group, out var target) && members.Contains(target))
            {
                targets.Remove(group);
                Add(group.Extends!.Value, TokenErrorKind.CircularExtends, group, message);
            }
            else
            {
                var last = group.Last;
                errors.Add(group.Layer, TokenErrorKind.CircularExtends, last.Holder?.KeySpan.Start ?? last.Span.Start, last, message);
            }
        }
    }
}

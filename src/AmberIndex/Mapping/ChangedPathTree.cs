using System;
using System.Collections.Generic;
using AmberIndex.Resolving;

namespace AmberIndex.Mapping;

/// <summary>
/// The paths one change touched, as a tree of names, built once per change and shared by every live mapping that reads it:
/// whether the change is at a member's path or below it is one walk down that path, where comparing the path with every
/// change was quadratic on a large change (a dictionary member of thousands of entries; CWE-407). Names are looked up as
/// slices, so a long group name is never copied once per token under it.
/// </summary>
internal sealed class ChangedPathTree
{
    private NameTable<ChangedPathTree>? children;

    public ChangedPathTree(IReadOnlyList<TokenChange> changes)
    {
        foreach (var change in changes)
        {
            var node = this;
            var path = change.Path;
            for (var start = 0; ; )
            {
                var dot = path.IndexOf('.', start);
                var end = dot < 0 ? path.Length : dot;
                var name = path.AsSpan(start, end - start);
                var child = node.children?.Find(name);
                if (child is null)
                {
                    child = new ChangedPathTree();
                    (node.children ??= new NameTable<ChangedPathTree>()).Set(name.ToString(), child);
                }

                node = child;
                if (dot < 0)
                {
                    break;
                }

                start = dot + 1;
            }
        }
    }

    private ChangedPathTree()
    {
    }

    /// <summary>Whether a change is at the path <paramref name="scopePath"/>.<paramref name="name"/> or below it.</summary>
    public bool Touches(string scopePath, string name)
    {
        var node = this;
        for (var start = 0; start < scopePath.Length && node is not null; )
        {
            var dot = scopePath.IndexOf('.', start);
            var end = dot < 0 ? scopePath.Length : dot;
            node = node.children?.Find(scopePath.AsSpan(start, end - start));
            start = end + 1;
        }

        return node?.children?.Find(name) is not null;
    }
}

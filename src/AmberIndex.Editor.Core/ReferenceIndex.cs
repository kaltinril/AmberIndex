using System;
using System.Collections.Generic;

namespace AmberIndex.Editor.Core;

/// <summary>
/// Which tokens name each token in their written values (<see cref="TokenInfo.GetReferencedPaths"/>: whole-value aliases
/// and <c>$ref</c> pointers, and those inside composite values), from one listing of the set.
/// </summary>
internal sealed class ReferenceIndex
{
    private readonly Dictionary<string, int> order = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> referrers = new(StringComparer.Ordinal);

    private ReferenceIndex()
    {
    }

    public static ReferenceIndex Build(IReadOnlyList<TokenInfo> listing)
    {
        var index = new ReferenceIndex();
        foreach (var info in listing)
        {
            index.order[info.Path] = index.order.Count;
            if (info.IsGroup)
            {
                continue;
            }

            foreach (var target in info.GetReferencedPaths())
            {
                if (!index.referrers.TryGetValue(target, out var list))
                {
                    index.referrers[target] = list = [];
                }

                list.Add(info.Path);
            }
        }

        return index;
    }

    /// <summary>
    /// Returns the tokens whose value names a token, in document order; for a group, the tokens outside it that name
    /// anything in it.
    /// </summary>
    public IReadOnlyList<string> UsedBy(string path, bool isGroup)
    {
        if (!isGroup)
        {
            return referrers.TryGetValue(path, out var list) ? list.ToArray() : [];
        }

        var inside = path + ".";
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (target, list) in referrers)
        {
            if (target == path || target.StartsWith(inside, StringComparison.Ordinal))
            {
                foreach (var referrer in list)
                {
                    if (!referrer.StartsWith(inside, StringComparison.Ordinal))
                    {
                        found.Add(referrer);
                    }
                }
            }
        }

        var sorted = new List<string>(found);
        sorted.Sort((a, b) => order.GetValueOrDefault(a).CompareTo(order.GetValueOrDefault(b)));
        return sorted;
    }

    /// <summary>Returns every token that reaches <paramref name="path"/> through one or more references.</summary>
    public HashSet<string> ReachingTokens(string path)
    {
        var reaching = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(path);
        while (pending.Count > 0)
        {
            if (!referrers.TryGetValue(pending.Pop(), out var list))
            {
                continue;
            }

            foreach (var referrer in list)
            {
                if (reaching.Add(referrer))
                {
                    pending.Push(referrer);
                }
            }
        }

        return reaching;
    }
}

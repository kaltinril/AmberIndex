using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <summary>
/// Which tokens each token's written value names, as a whole-value alias or inside a composite value (a shadow's
/// <c>"color": "{tint}"</c>), and the reverse, from one listing of the set.
/// </summary>
internal sealed class ReferenceIndex
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly Dictionary<string, int> order = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> referrers = new(StringComparer.Ordinal);

    private ReferenceIndex()
    {
    }

    public static ReferenceIndex Build(IReadOnlyList<TokenInfo> listing)
    {
        var index = new ReferenceIndex();
        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var info in listing)
        {
            index.order[info.Path] = index.order.Count;
            if (info.IsGroup || info.WrittenValue is not { } written)
            {
                continue;
            }

            targets.Clear();
            Collect(written, targets);
            foreach (var target in targets)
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

    private static void Collect(RawTokenValue written, HashSet<string> targets)
    {
        if (written.Kind is not (RawValueKind.String or RawValueKind.Object or RawValueKind.Array))
        {
            return;
        }

        try
        {
            using var json = JsonDocument.Parse(written.Utf8, Lenient);
            Collect(json.RootElement, targets);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Text that is not JSON, or a string with an unpaired surrogate escape, names nothing the editor can follow.
        }
    }

    private static void Collect(JsonElement element, HashSet<string> targets)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                if (element.GetString() is { } text && TokenDetails.AliasText(text) == text)
                {
                    targets.Add(text[1..^1]);
                }

                break;
            case JsonValueKind.Object:
                foreach (var member in element.EnumerateObject())
                {
                    Collect(member.Value, targets);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Collect(item, targets);
                }

                break;
        }
    }
}

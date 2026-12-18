using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <summary>
/// Compares one layer's text before and after a rename or move, member by member: every own member (<c>$value</c>,
/// <c>$extends</c>, ...) of a token or group outside the moved item whose text changed is a reference the edit rewrote,
/// since a rename or move changes nothing else outside the item.
/// </summary>
internal static class RewriteFinder
{
    public static void Find(List<ReferenceRewrite> rewrites, EditorLayer layer, byte[] before, byte[] after, string oldPath)
    {
        using var old = WrittenJson.Parse(before);
        using var now = WrittenJson.Parse(after);
        if (old is null || now is null)
        {
            return;
        }

        var inside = oldPath + ".";
        var pending = new Stack<(string Path, JsonElement Old, JsonElement New)>();
        pending.Push((string.Empty, old.RootElement, now.RootElement));
        var found = new List<ReferenceRewrite>();
        while (pending.Count > 0)
        {
            var (path, oldItem, newItem) = pending.Pop();
            var children = new List<(string, JsonElement, JsonElement)>();
            var newMembers = Occurrences(newItem);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var member in oldItem.EnumerateObject())
            {
                // A name written twice: the n-th occurrence before the edit is the n-th after it, since a rename or move
                // rewrites members in place and adds or removes none outside the item.
                var name = member.Name;
                var occurrence = seen.TryGetValue(name, out var count) ? count : 0;
                seen[name] = occurrence + 1;
                var hasNew = newMembers.TryGetValue(name, out var matches) && occurrence < matches.Count;
                if (name.StartsWith('$'))
                {
                    var text = member.Value.GetRawText();
                    var rewritten = hasNew ? matches![occurrence].GetRawText() : string.Empty;
                    if (!string.Equals(text, rewritten, StringComparison.Ordinal))
                    {
                        found.Add(new ReferenceRewrite(layer, path, name, text, rewritten));
                    }

                    continue;
                }

                var childPath = path.Length == 0 ? name : path + "." + name;
                if (member.Value.ValueKind == JsonValueKind.Object && childPath != oldPath && !childPath.StartsWith(inside, StringComparison.Ordinal)
                    && hasNew && matches![occurrence].ValueKind == JsonValueKind.Object)
                {
                    children.Add((childPath, member.Value, matches[occurrence]));
                }
            }

            // Pushed last first, so the walk keeps file order.
            for (var i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }

        rewrites.AddRange(found);
    }

    private static Dictionary<string, List<JsonElement>> Occurrences(JsonElement item)
    {
        var members = new Dictionary<string, List<JsonElement>>(StringComparer.Ordinal);
        foreach (var member in item.EnumerateObject())
        {
            if (!members.TryGetValue(member.Name, out var list))
            {
                members.Add(member.Name, list = []);
            }

            list.Add(member.Value);
        }

        return members;
    }
}

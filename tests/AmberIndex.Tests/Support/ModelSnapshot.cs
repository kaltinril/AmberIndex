using System.Collections.Generic;
using AmberIndex.Reading;

namespace AmberIndex.Tests.Support;

/// <summary>
/// Describes a document's whole tree as lines (every object's path, kind and span, every member's name, role, value kind
/// and spans), so two documents can be compared as models (T03.10.1): an edited document must be the model its saved
/// bytes load as.
/// </summary>
internal static class ModelSnapshot
{
    public static List<string> Of(TokenDocument document)
    {
        var lines = new List<string>();
        if (document.Root is not { } root)
        {
            lines.Add("(no tree)");
            return lines;
        }

        var open = new Stack<ObjectNode>();
        open.Push(root);
        while (open.Count > 0)
        {
            var node = open.Pop();
            lines.Add($"{node.Path}|{node.Kind}|{node.Span.Start}+{node.Span.Length}|{node.IsAddressable}");
            foreach (var member in node.Members)
            {
                lines.Add($"  {member.Key}|{member.Role}|{member.ValueKind}|{member.KeySpan.Start}|{member.ValueSpan.Start}+{member.ValueSpan.Length}|{member.Text}");
                if (member.Node is { } child)
                {
                    open.Push(child);
                }
            }
        }

        return lines;
    }
}

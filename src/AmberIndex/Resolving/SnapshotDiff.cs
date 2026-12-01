using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Internal;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Resolving;

/// <summary>
/// The changes between two resolved states (object model section 6, "Diff for change events"): by path and resolved
/// value, never by text, so a change that alters no resolved value yields nothing. A token's value is its own, or the
/// last good value a token set carried forward while it is in error; a token with neither has no value and counts as
/// absent.
/// </summary>
/// <remarks>
/// The two merged views are walked together by name, so no path is built except for a token that changed. Changes come
/// in the new state's listing order, then the removed paths in the old state's order.
/// </remarks>
internal static class SnapshotDiff
{
    private static readonly JsonReaderOptions Reading = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static List<TokenChange> Compute(EffectiveGroup? before, EffectiveGroup? after)
    {
        var changes = new List<TokenChange>();
        Walk(after, before, (now, was) =>
        {
            if (now.Good() is not { } value)
            {
                return;
            }

            if (was?.Good() is not { } old)
            {
                changes.Add(new TokenChange(now.Path, TokenChangeKind.Added, null, value));
            }
            else if (!Same(old, value))
            {
                changes.Add(new TokenChange(now.Path, TokenChangeKind.Updated, old, value));
            }
        });

        Walk(before, after, (was, now) =>
        {
            if (was.Good() is { } old && now?.Good() is null)
            {
                changes.Add(new TokenChange(was.Path, TokenChangeKind.Removed, old, null));
            }
        });

        return changes;
    }

    /// <summary>The change between two versions of one token at the same path: none, or one update.</summary>
    public static List<TokenChange> Single(ResolvedToken before, ResolvedToken after)
    {
        var changes = new List<TokenChange>(1);
        if (before.Good() is { } old && after.Good() is { } value && !Same(old, value))
        {
            changes.Add(new TokenChange(after.Path, TokenChangeKind.Updated, old, value));
        }

        return changes;
    }

    /// <summary>Returns whether two values are the same resolved value: kind, type, and number or JSON.</summary>
    public static bool Same(TokenValue a, TokenValue b) =>
        a.Kind == b.Kind
        && string.Equals(a.Type, b.Type, StringComparison.Ordinal)
        && (a.Kind == TokenValueKind.Number ? a.Number == b.Number : SameJson(a.Raw.Utf8.Span, b.Raw.Utf8.Span));

    // Every token of one view, in listing order, with the token at the same path in the other view, if any.
    private static void Walk(EffectiveGroup? root, EffectiveGroup? other, Action<ResolvedToken, ResolvedToken?> visit)
    {
        if (root is null)
        {
            return;
        }

        var open = new List<(EffectiveGroup Group, EffectiveGroup? Other, int Next)> { (root, other, 0) };
        while (open.Count > 0)
        {
            var (group, pair, next) = open[open.Count - 1];
            if (next == group.Children.Count)
            {
                open.RemoveAt(open.Count - 1);
                continue;
            }

            open[open.Count - 1] = (group, pair, next + 1);
            var entry = group.Children[next];
            var counterpart = pair?.Find(entry.Name);
            if (entry.Group is { } child)
            {
                open.Add((child, counterpart?.Group, 0));
            }
            else if (entry.Token is { } token)
            {
                visit(token, counterpart?.Token);
            }
        }
    }

    // The same JSON with insignificant whitespace and comments removed (project_decisions.md, Architecture): token by
    // token, strings by their decoded text, numbers by value, so -0 equals 0 and 1.0 equals 1.
    private static bool SameJson(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.SequenceEqual(b))
        {
            return true;
        }

        var left = new Utf8JsonReader(a, Reading);
        var right = new Utf8JsonReader(b, Reading);
        try
        {
            while (true)
            {
                var more = left.Read();
                if (more != right.Read())
                {
                    return false;
                }

                if (!more)
                {
                    return true;
                }

                if (left.TokenType != right.TokenType || !SameToken(ref left, ref right))
                {
                    return false;
                }
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // Text the loader already read, so nothing here throws; kept so a comparison can never escape a reload.
            return false;
        }
    }

    private static bool SameToken(ref Utf8JsonReader left, ref Utf8JsonReader right)
    {
        switch (left.TokenType)
        {
            case JsonTokenType.PropertyName or JsonTokenType.String:
                if (!left.ValueIsEscaped && !right.ValueIsEscaped)
                {
                    return left.ValueSpan.SequenceEqual(right.ValueSpan);
                }

                // An escaped unpaired surrogate has no text; the bytes, which already differ, decide.
                return JsonStrings.TryGetString(ref left, out var a) && JsonStrings.TryGetString(ref right, out var b)
                    && string.Equals(a, b, StringComparison.Ordinal);
            case JsonTokenType.Number:
                return JsonNumber.TryParseDouble(left.ValueSpan, out var x) && JsonNumber.TryParseDouble(right.ValueSpan, out var y)
                    ? x == y
                    : left.ValueSpan.SequenceEqual(right.ValueSpan);
            default:
                return true;
        }
    }
}

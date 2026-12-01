using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

    public static List<TokenChange> Compute(EffectiveGroup? before, EffectiveGroup? after) => Compute(before, after, new SameValues());

    public static List<TokenChange> Compute(EffectiveGroup? before, EffectiveGroup? after, SameValues same)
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
            else if (!same.Same(old, value))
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
        if (before.Good() is { } old && after.Good() is { } value && !new SameValues().Same(old, value))
        {
            changes.Add(new TokenChange(after.Path, TokenChangeKind.Updated, old, value));
        }

        return changes;
    }

    /// <summary>
    /// Compares resolved values: kind, type, and the number (as a double and as the float its text rounds to), the typed
    /// value (by its <c>Equals</c>, so an alias inside a composite counts by what it resolves to and members in another
    /// order are the same value), or, for a raw value, the JSON. Each distinct pair of values is compared in full once:
    /// every token resolving to one place shares that place's typed value and source bytes, so many aliases of one large
    /// value cost one comparison of it, not one each.
    /// </summary>
    internal sealed class SameValues
    {
        private Dictionary<(object, object), bool>? typed;
        private Dictionary<(ReadOnlyMemory<byte>, ReadOnlyMemory<byte>), bool>? json;

        // The full comparisons made, for the tests that keep the diff linear.
        internal int FullComparisons { get; private set; }

        public bool Same(TokenValue a, TokenValue b)
        {
            if (a.Kind != b.Kind || !string.Equals(a.Type, b.Type, StringComparison.Ordinal))
            {
                return false;
            }

            if (a.Kind == TokenValueKind.Number)
            {
                return a.Number == b.Number && a.Single == b.Single;
            }

            if (a.Typed is { } x && b.Typed is { } y)
            {
                if (ReferenceEquals(x, y))
                {
                    return true;
                }

                typed ??= new Dictionary<(object, object), bool>(ByReference.Instance);
                if (!typed.TryGetValue((x, y), out var equal))
                {
                    FullComparisons++;
                    equal = x.Equals(y);
                    typed[(x, y)] = equal;
                }

                return equal;
            }

            var key = (a.Raw.Utf8, b.Raw.Utf8);
            json ??= [];
            if (!json.TryGetValue(key, out var same))
            {
                FullComparisons++;
                same = SameJson(a.Raw.Utf8.Span, b.Raw.Utf8.Span);
                json[key] = same;
            }

            return same;
        }

        // Typed values keyed by identity: their own Equals is the full comparison the memo exists to avoid repeating.
        private sealed class ByReference : IEqualityComparer<(object, object)>
        {
            public static readonly ByReference Instance = new();

            public bool Equals((object, object) a, (object, object) b) => ReferenceEquals(a.Item1, b.Item1) && ReferenceEquals(a.Item2, b.Item2);

            public int GetHashCode((object, object) key) =>
                unchecked((RuntimeHelpers.GetHashCode(key.Item1) * 31) + RuntimeHelpers.GetHashCode(key.Item2));
        }
    }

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

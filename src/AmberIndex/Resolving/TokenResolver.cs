using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Values;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>The tokens of a resolved document, in document order, and the problems resolution found.</summary>
internal sealed class ResolvedTokens
{
    private readonly ObjectNode? root;
    private readonly Dictionary<ObjectNode, ResolvedToken> byNode;

    internal ResolvedTokens(ObjectNode? root, List<ResolvedToken> tokens, Dictionary<ObjectNode, ResolvedToken> byNode, TokenError[] errors)
    {
        this.root = root;
        Tokens = tokens;
        this.byNode = byNode;
        Errors = Array.AsReadOnly(errors);
    }

    public IReadOnlyList<ResolvedToken> Tokens { get; }

    /// <summary>Gets the problems resolution found, in source order; the document's own load errors are not repeated.</summary>
    public IReadOnlyList<TokenError> Errors { get; }

    public bool TryGet(string path, out ResolvedToken token)
    {
        token = null!;
        return TokenPath.TryParse(path, out var parsed) && TryGet(parsed, out token);
    }

    internal bool TryGet(TokenPath path, out ResolvedToken token)
    {
        token = null!;
        return TokenResolver.Navigate(root, path) is { } node && byNode.TryGetValue(node, out token!);
    }

    /// <summary>Returns the addressable group a path names, or null.</summary>
    internal ObjectNode? FindGroup(TokenPath path) => TokenResolver.Navigate(root, path) is { Kind: NodeKind.Group } group ? group : null;

    /// <summary>Returns the token for an addressable token node, or null.</summary>
    internal ResolvedToken? Of(ObjectNode node) => byNode.TryGetValue(node, out var token) ? token : null;

    internal ObjectNode? Root => root;
}

/// <summary>
/// Determines every addressable token's type: its own <c>$type</c>, else the resolved type of the token its whole value
/// references, else the nearest group's <c>$type</c> (spec 5.2.2; conformance matrix A05); follows curly-brace aliases and
/// <c>$ref</c> JSON Pointers to the value they resolve to (spec 7.1, 7.2.2, 7.3), and reports what stops one (spec 7.4.5).
/// Never guesses a type from a value.
/// </summary>
/// <remarks>
/// One depth-first walk over the reference graph, with an explicit stack: a token waits on the token its reference names,
/// and a pointer into a value then walks the rest of the pointer inside that token's value, waiting again on each
/// reference it meets there. A token met again while it is on the stack closes a cycle; every finished token is final.
/// Each token is resolved once, so the work is linear in the tokens and the references written, and no recursion depends
/// on the input. Aliases and pointers resolve over one document here; the layer merge (F02.8) and <c>$extends</c>
/// (F02.6) change only what a path names.
/// </remarks>
internal static class TokenResolver
{
    private const int NotVisited = 0;
    private const int OnStack = 1;
    private const int Finished = 2;

    private const string RefMember = "$ref";

    // A cycle's message names this many of its tokens, then how many more: every token of the cycle reports the shared
    // message at its own path, so naming all of them adds nothing and grows with the cycle.
    private const int CycleNamesShown = 10;

    private static readonly JsonReaderOptions ValueReading = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = DocumentReader.MaxDepth + 1,
    };

    public static ResolvedTokens Resolve(TokenDocument document) => document.Resolve();

    internal static ResolvedTokens Resolve(byte[] source, ObjectNode? root, bool strict)
    {
        var tokens = new List<ResolvedToken>();
        var byNode = new Dictionary<ObjectNode, ResolvedToken>();
        var errors = new ErrorCollector(strict);
        var resolved = new ResolvedTokens(root, tokens, byNode, []);
        if (root is not null)
        {
            Collect(root, tokens, byNode);
            var walker = new Walker(resolved, errors);
            foreach (var token in tokens)
            {
                if (token.Visit == NotVisited)
                {
                    walker.Walk(token);
                }
            }
        }

        return new ResolvedTokens(root, tokens, byNode, errors.ToErrors(source, DocumentReader.HasUtf8Bom(source) ? 3 : 0));
    }

    // The addressable object a path names, found name by name from the root; names never hold a period (spec 5.1.1).
    // Paths are never built to look one up, so a long group name is not copied once per token under it.
    internal static ObjectNode? Navigate(ObjectNode? root, TokenPath path)
    {
        var node = root;
        foreach (var segment in path.Segments)
        {
            node = node?.FindChild(segment.ToString());
        }

        return node is not null && node != root && node.IsAddressable ? node : null;
    }

    // Every token a dot path reaches, in document order: groups are entered, tokens are not (their children are raw, spec
    // 6.1), and superseded duplicates and objects with unaddressable names are skipped.
    private static void Collect(ObjectNode root, List<ResolvedToken> tokens, Dictionary<ObjectNode, ResolvedToken> byNode)
    {
        var open = new List<(ObjectNode Group, int Next)> { (root, 0) };
        while (open.Count > 0)
        {
            var (group, next) = open[open.Count - 1];
            if (next == group.Members.Count)
            {
                open.RemoveAt(open.Count - 1);
                continue;
            }

            open[open.Count - 1] = (group, next + 1);
            var member = group.Members[next];
            if (member.SupersededBy is not null
                || member.Node is not { HasUnaddressableName: false } child
                || member.Role is not (MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken))
            {
                continue;
            }

            if (child.Kind == NodeKind.Group)
            {
                open.Add((child, 0));
            }
            else
            {
                var token = new ResolvedToken(child);
                tokens.Add(token);
                byNode.Add(child, token);
            }
        }
    }

    // A {"$ref": "..."} object whose one member is a string $ref (matrix A07 (2)): its pointer text and where the string
    // starts. Any other object is ordinary content.
    private static bool TryReadRefObject(ReadOnlySpan<byte> utf8, int offset, out string pointer, out TextSpan pointerSpan)
    {
        pointer = string.Empty;
        pointerSpan = default;
        var reader = new Utf8JsonReader(utf8, ValueReading);
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject
                || !reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals(RefMember)
                || !reader.Read() || reader.TokenType != JsonTokenType.String)
            {
                return false;
            }

            pointerSpan = new TextSpan(offset + (int)reader.TokenStartIndex, reader.ValueSpan.Length + 2);
            pointer = reader.GetString()!;
            return reader.Read() && reader.TokenType == JsonTokenType.EndObject;
        }
        catch (InvalidOperationException)
        {
            // An escaped unpaired surrogate: the loader reported it; such text names nothing.
            return false;
        }
    }

    // RFC 6901: one step into an object member (the last of its name, D-07) or an array index ("0", or digits with no
    // leading zero; "-" names nothing to read).
    private static bool TryStep(ReadOnlySpan<byte> utf8, int offset, string segment, out TextSpan span, out RawValueKind kind)
    {
        span = default;
        kind = default;
        var reader = new Utf8JsonReader(utf8, ValueReading);
        try
        {
            reader.Read();
            var found = false;
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var matches = reader.GetString() == segment;
                    reader.Read();
                    if (matches)
                    {
                        found = true;
                        Locate(ref reader, offset, out span, out kind);
                    }

                    reader.Skip();
                }

                return found;
            }

            if (reader.TokenType != JsonTokenType.StartArray || !TryParseIndex(segment, out var index))
            {
                return false;
            }

            for (var i = 0; reader.Read() && reader.TokenType != JsonTokenType.EndArray; i++)
            {
                if (i == index)
                {
                    Locate(ref reader, offset, out span, out kind);
                    return true;
                }

                reader.Skip();
            }

            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void Locate(ref Utf8JsonReader reader, int offset, out TextSpan span, out RawValueKind kind)
    {
        var start = offset + (int)reader.TokenStartIndex;
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                kind = reader.TokenType == JsonTokenType.StartObject ? RawValueKind.Object : RawValueKind.Array;
                var copy = reader;
                copy.Skip();
                span = TextSpan.FromBounds(start, offset + (int)copy.TokenStartIndex + 1);
                return;
            case JsonTokenType.String:
                kind = RawValueKind.String;
                span = new TextSpan(start, reader.ValueSpan.Length + 2);
                return;
            default:
                kind = reader.TokenType switch
                {
                    JsonTokenType.Number => RawValueKind.Number,
                    JsonTokenType.True => RawValueKind.True,
                    JsonTokenType.False => RawValueKind.False,
                    _ => RawValueKind.Null,
                };
                span = new TextSpan(start, reader.ValueSpan.Length);
                return;
        }
    }

    private static bool TryParseIndex(string segment, out int index)
    {
        index = 0;
        if (segment.Length == 0 || segment.Length > 9 || (segment[0] == '0' && segment.Length > 1))
        {
            return false;
        }

        foreach (var c in segment)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }

            index = (index * 10) + (c - '0');
        }

        return true;
    }

    // The parsers have already read the string; only an escaped unpaired surrogate fails here, and it is no alias.
    private static bool TryReadString(ReadOnlySpan<byte> utf8, out string text)
    {
        var reader = new Utf8JsonReader(utf8);
        try
        {
            reader.Read();
            text = reader.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static bool Nothing(out IReadOnlyList<ValueReference> found)
    {
        found = [];
        return true;
    }

    private sealed class Walker
    {
        private readonly ResolvedTokens resolved;
        private readonly ErrorCollector errors;
        private readonly List<ResolvedToken> stack = [];

        public Walker(ResolvedTokens resolved, ErrorCollector errors)
        {
            this.resolved = resolved;
            this.errors = errors;
        }

        public void Walk(ResolvedToken start)
        {
            Push(start);
            while (stack.Count > 0)
            {
                var token = stack[stack.Count - 1];
                var need = Advance(token);
                if (need is null)
                {
                    stack.RemoveAt(stack.Count - 1);
                    Finish(token);
                }
                else if (need.Visit == OnStack)
                {
                    FinishCycle(need.WalkIndex);
                }
                else
                {
                    Push(need);
                }
            }
        }

        private void Push(ResolvedToken token)
        {
            token.Visit = OnStack;
            token.WalkIndex = stack.Count;
            stack.Add(token);
            Begin(token);
        }

        // Reads the token's own whole-value reference, if any, and reports one that names nothing.
        private void Begin(ResolvedToken token)
        {
            var node = token.Node;
            if (node.Kind == NodeKind.Reference)
            {
                var member = node.RefMember!;
                token.ReferenceAt = member.ValueSpan.Start;
                if (member.Text is { } pointer)
                {
                    Refer(token, pointer, member.ValueSpan.Start, [], whole: true);
                }
                else
                {
                    // An escaped unpaired surrogate, reported at load.
                    Break(token, token);
                }

                return;
            }

            if (node.RefMember is not null)
            {
                // $ref beside $value: RefAndValue, reported at load (matrix A07 (4)).
                Break(token, token);
                return;
            }

            var value = node.ValueMember!;
            token.ReferenceAt = value.ValueSpan.Start;
            if (value is { ValueKind: RawValueKind.String, Text: { } text })
            {
                Alias(token, text, value.ValueSpan.Start, whole: true);
            }
            else if (value.ValueKind == RawValueKind.Object && TryReadRefObject(node.Bytes(value.ValueSpan), value.ValueSpan.Start, out var pointer, out var at))
            {
                token.ReferenceAt = at.Start;
                Refer(token, pointer, at.Start, [], whole: true);
            }
        }

        // A curly-brace alias: the token now needs its target. A malformed one, or one naming no token, is reported here.
        private void Alias(ResolvedToken token, string text, int at, bool whole)
        {
            var kind = AliasSyntax.Parse(text, out var path, out _);
            if (kind == CurlyReferenceKind.NotAReference)
            {
                return;
            }

            if (kind == CurlyReferenceKind.Reference && resolved.TryGet(path, out var target))
            {
                Need(token, target, whole);
                return;
            }

            if (kind == CurlyReferenceKind.Invalid)
            {
                token.HasMalformedReference = true;
                BrokenReference(token, TokenErrorKind.InvalidAliasSyntax, at,
                    $"The value of '{token.Path}' is written in braces but is not a valid alias: a dot path of token names, with no empty name, no brace inside, and no name starting with $ except a final $root (spec 7.4.5).");
            }
            else if (resolved.FindGroup(path) is { } group)
            {
                var root = group.FindChild("$root") is { Kind: not NodeKind.Group } ? $" To alias its root token, write {{{path.Text}.$root}} (spec 6.2)." : string.Empty;
                BrokenReference(token, TokenErrorKind.AliasToGroup, at,
                    $"The alias in '{token.Path}' names the group '{path.Text}'; an alias can only name a token (spec 7.1.1).{root}");
            }
            else
            {
                BrokenReference(token, TokenErrorKind.MissingAliasTarget, at,
                    $"The alias in '{token.Path}' names '{path.Text}', which is not a token in the document (spec 7.4.5).");
            }
        }

        // A $ref pointer: the token now needs the token it names, then walks the rest of the pointer in that token's
        // value, before the segments it had left (after).
        private void Refer(ResolvedToken token, string pointer, int at, IEnumerable<string> after, bool whole)
        {
            if (!JsonPointer.TryParse(pointer, out var segments, out var syntax))
            {
                if (syntax == PathSyntaxError.ExternalReference)
                {
                    BrokenReference(token, TokenErrorKind.ExternalReference, at,
                        $"The $ref in '{token.Path}' names another file or a URL; only same-document pointers (#/...) are read, and nothing is ever opened (spec 7.4.1).");
                }
                else
                {
                    token.HasMalformedReference = true;
                    BrokenReference(token, TokenErrorKind.InvalidPointer, at,
                        $"The $ref in '{token.Path}' is not a valid JSON Pointer: it must start with #/, and ~ may only be followed by 0 or 1 (RFC 6901; spec 7.1.2).");
                }

                return;
            }

            var target = JsonPointer.ToTarget(segments);
            var (node, problem) = Find(target);
            if (node is null || resolved.Of(node) is not { } named)
            {
                var message = problem == TokenErrorKind.MissingPointerTarget
                    ? $"The $ref in '{token.Path}' points at a location that does not exist (spec 7.4.5)."
                    : $"The $ref in '{token.Path}' points at a group, a property or other data, not a token or a place in a token's value (spec 7.1.2).";
                BrokenReference(token, problem, at, message);
                return;
            }

            var remaining = token.Remaining ??= new Stack<string>();
            var restore = new List<string>(after);
            for (var i = restore.Count - 1; i >= 0; i--)
            {
                remaining.Push(restore[i]);
            }

            for (var i = target.Tail.Count - 1; i >= 0; i--)
            {
                remaining.Push(target.Tail[i]);
            }

            Need(token, named, whole && target.Tail.Count == 0);
        }

        private static void Need(ResolvedToken token, ResolvedToken target, bool whole)
        {
            if (whole)
            {
                token.Target = target;
                token.IsWholeReference = true;
            }
            else
            {
                token.Target ??= target;
            }

            token.Need = target;
            token.Location = null;
        }

        // What a pointer names, by object model section 3: a token (its value, read whole or walked by the tail), or why not.
        private (ObjectNode? Token, TokenErrorKind Problem) Find(JsonPointerTarget target)
        {
            switch (target.Kind)
            {
                case JsonPointerTargetKind.Node:
                    return Walk(target.Path, valueOf: false);
                case JsonPointerTargetKind.Value:
                    return Walk(target.Path, valueOf: true);
                case JsonPointerTargetKind.Metadata:
                    return (null, TokenErrorKind.PointerTargetNotToken);
                default:
                    if (string.IsNullOrEmpty(target.Prefix.Text))
                    {
                        return (null, TokenErrorKind.MissingPointerTarget);
                    }

                    var (reached, _) = Walk(target.Prefix, valueOf: false, stopAtToken: true);
                    return (null, reached is not null ? TokenErrorKind.PointerTargetNotToken : TokenErrorKind.MissingPointerTarget);
            }
        }

        // Walks a path name by name. A token met before the end means the pointer goes into data inside it; a member that is
        // not a token or group is other data; a missing name is a missing location. A group at the end is not a token, and
        // has no $value to point into.
        private (ObjectNode? Node, TokenErrorKind Problem) Walk(TokenPath path, bool valueOf, bool stopAtToken = false)
        {
            var node = resolved.Root;
            var count = 0;
            foreach (var segment in path.Segments)
            {
                if (node is null || node.Kind != NodeKind.Group)
                {
                    return stopAtToken ? (node, default) : (null, TokenErrorKind.PointerTargetNotToken);
                }

                var name = segment.ToString();
                var member = node.Find(name);
                if (member is null)
                {
                    return (null, TokenErrorKind.MissingPointerTarget);
                }

                if (member.Node is not { } child || !(child.IsAddressable && node.FindChild(name) == child))
                {
                    return (null, valueOf ? TokenErrorKind.MissingPointerTarget : TokenErrorKind.PointerTargetNotToken);
                }

                node = child;
                count++;
            }

            if (stopAtToken)
            {
                return (node is { Kind: not NodeKind.Group } && count > 0 ? node : null, default);
            }

            return node is null || count == 0 || node.Kind == NodeKind.Group
                ? (null, valueOf ? TokenErrorKind.MissingPointerTarget : TokenErrorKind.PointerTargetNotToken)
                : (node, default);
        }

        // Moves the token's resolution on as far as it can go: returns the token it waits on, or null when it is done.
        private ResolvedToken? Advance(ResolvedToken token)
        {
            while (true)
            {
                if (token.HasBrokenReference || (token.IsBroken && token.BrokenBy == token))
                {
                    return null;
                }

                if (token.Need is { } need)
                {
                    if (need.Visit != Finished)
                    {
                        return need;
                    }

                    if (need.IsBroken)
                    {
                        Depend(token, need.BrokenBy!);
                        return null;
                    }

                    token.Location = need.Location;
                    token.Need = null;
                }

                if (token.Location is null)
                {
                    var value = token.Node.ValueMember!;
                    token.Location = new ValueLocation(token, value.ValueSpan, value.ValueKind, string.Empty);
                    return null;
                }

                if (token.Remaining is not { Count: > 0 } remaining)
                {
                    return null;
                }

                var segment = remaining.Pop();
                var at = token.Location;
                var holder = at.Holder.Node;
                if (!TryStep(holder.Bytes(at.Span), at.Span.Start, segment, out var span, out var kind))
                {
                    BrokenReference(token, TokenErrorKind.MissingPointerTarget, token.ReferenceAt,
                        $"The $ref in '{token.Path}' points at a location that does not exist (spec 7.4.5).");
                    return null;
                }

                var pointer = at.Pointer + "/" + segment;
                token.Location = new ValueLocation(at.Holder, span, kind, pointer);
                FollowReferenceAt(token, holder, span, kind, pointer, at.Holder);
            }
        }

        // Spec 7.3: a pointer walk follows a reference it lands on: a {"$ref"} object anywhere, or an alias where the
        // holder's composite type lets one stand (matrix A18, as its parser lists them).
        private void FollowReferenceAt(ResolvedToken token, ObjectNode holder, TextSpan span, RawValueKind kind, string pointer, ResolvedToken holderToken)
        {
            var after = token.Remaining!.ToArray();
            if (kind == RawValueKind.Object && TryReadRefObject(holder.Bytes(span), span.Start, out var inner, out var innerAt))
            {
                token.Remaining.Clear();
                Refer(token, inner, innerAt.Start, after, whole: false);
                return;
            }

            if (kind != RawValueKind.String)
            {
                return;
            }

            foreach (var site in holderToken.References)
            {
                if (site.Syntax == ValueReferenceSyntax.Curly && site.Span.Start == span.Start && string.Equals(site.Pointer, pointer, StringComparison.Ordinal))
                {
                    token.Remaining.Clear();
                    foreach (var segment in Reversed(after))
                    {
                        token.Remaining.Push(segment);
                    }

                    if (resolved.TryGet(site.Target, out var target))
                    {
                        Need(token, target, whole: false);
                    }
                    else
                    {
                        BrokenReference(token, TokenErrorKind.MissingAliasTarget, token.ReferenceAt,
                            $"The $ref in '{token.Path}' leads to an alias naming '{site.Target.Text}', which is not a token in the document (spec 7.4.5).");
                    }

                    return;
                }
            }
        }

        private static IEnumerable<string> Reversed(string[] items)
        {
            for (var i = items.Length - 1; i >= 0; i--)
            {
                yield return items[i];
            }
        }

        // Spec 7.2.3: every token in the cycle is reported, each message naming the cycle. One message is shared, so a
        // cycle of n tokens costs memory linear in n.
        private void FinishCycle(int cycleStart)
        {
            var entry = stack[cycleStart];
            var length = stack.Count - cycleStart;
            var cycle = new StringBuilder("The reference chain ");
            for (var i = cycleStart; i < stack.Count && i - cycleStart < CycleNamesShown; i++)
            {
                cycle.Append(stack[i].Path).Append(" -> ");
            }

            if (length > CycleNamesShown)
            {
                cycle.Append("... (").Append((length - CycleNamesShown).ToString(CultureInfo.InvariantCulture)).Append(" more) -> ");
            }

            var message = cycle.Append(entry.Path).Append(" is circular, so none of its tokens has a value (spec 7.2.3).").ToString();
            for (var i = cycleStart; i < stack.Count; i++)
            {
                var token = stack[i];
                token.Visit = Finished;
                token.Need = null;
                SetOwnType(token);
                token.IsBroken = true;
                token.IsInCycle = true;
                token.BrokenBy = entry;
                token.ValueToken = null;
                errors.Add(TokenErrorKind.CircularAlias, token.ReferenceAt, token.Path, message);
                RecordReferences(token);
            }

            // An untyped token takes the resolved type of the token its whole value names (spec 5.2.2), so types flow
            // backwards round the cycle from its typed tokens; two rounds reach every token.
            for (var step = 0; step < 2 * length; step++)
            {
                var index = length - 1 - (step % length);
                var token = stack[cycleStart + index];
                var next = stack[cycleStart + ((index + 1) % length)];
                if (token.IsWholeReference && token.Node.TypeMember is null && token.Type is null && next.Type is not null)
                {
                    token.Type = next.Type;
                    token.TypeMember = next.TypeMember;
                    token.TypeSource = TypeSource.Reference;
                }
            }

            stack.RemoveRange(cycleStart, length);
        }

        // Types the token and sets its value, once everything it needs is finished.
        private void Finish(ResolvedToken token)
        {
            token.Visit = Finished;
            if (token.Node.TypeMember is not null)
            {
                SetOwnType(token);
            }
            else if (token.IsWholeReference && token.Target is { } target)
            {
                token.Type = target.Type;
                token.TypeMember = target.TypeMember;
                token.TypeSource = target.Type is null ? TypeSource.None : TypeSource.Reference;
            }
            else
            {
                // A value that is no reference, a pointer into a value (it supplies no type, object model section 8), or a
                // malformed reference, which names no target: typed like a literal. One whose target is missing or not a
                // token has no type, and its own error says why.
                var report = !token.IsBroken;
                if (!token.HasBrokenReference || token.HasMalformedReference)
                {
                    SetGroupType(token, report);
                }
            }

            if (!token.IsBroken && token.TypeSource == TypeSource.Explicit && token.IsWholeReference
                && !string.Equals(token.Type, token.Target!.Type, StringComparison.Ordinal))
            {
                Break(token, token);
                errors.Add(TokenErrorKind.TypeMismatch, token.ReferenceAt, token.Path,
                    $"The $type of '{token.Path}' differs from the type of the token its reference names, '{token.Target.Path}' (spec 7.4.5).");
            }

            if (!token.IsBroken)
            {
                var location = token.Location!;
                token.ValueToken = location.Holder;
                token.Value = location.Holder.Node.Raw(location.Span, location.Kind, token.Type);
            }
            else
            {
                token.ValueToken = null;
                token.Value = null;
            }

            token.Remaining = null;
            RecordReferences(token);
        }

        private void Depend(ResolvedToken token, ResolvedToken cause)
        {
            Break(token, cause);
            token.Need = null;

            // One message per cause: the error's path says which dependent it is, and a long cause name is not copied once
            // per dependent.
            cause.DependentMessage ??= cause.IsInCycle
                ? $"This token's reference leads to the circular reference chain at '{cause.Path}', so it has no value either."
                : $"This token's reference leads to the error at '{cause.Path}', so it has no value either.";
            errors.Add(TokenErrorKind.DependsOnBrokenToken, token.ReferenceAt, token.Path, cause.DependentMessage);
        }

        private void BrokenReference(ResolvedToken token, TokenErrorKind kind, int at, string message)
        {
            token.HasBrokenReference = true;
            token.Need = null;
            Break(token, token);
            errors.Add(kind, at, token.Path, message);
        }

        // The token's own $type; one that is not a string is reported where it is written (InvalidPropertyValue, at load)
        // and leaves the token untyped and broken.
        private void SetOwnType(ResolvedToken token)
        {
            if (token.Node.TypeMember is not { } own)
            {
                return;
            }

            if (own.Text is null)
            {
                Break(token, token);
                return;
            }

            token.Type = own.Text;
            token.TypeMember = own;
            token.TypeSource = TypeSource.Explicit;
            ReportUnknownType(token, own);
        }

        private void SetGroupType(ResolvedToken token, bool reportMissing)
        {
            var key = token.Node.Holder!.KeySpan.Start;
            if (TypeDetermination.DeclaringNode(token.Node) is not { } group)
            {
                Break(token, token);
                if (reportMissing)
                {
                    errors.Add(TokenErrorKind.MissingType, key, token.Path,
                        $"No type can be determined for '{token.Path}': it has no $type, its value names no token whose type it takes, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.");
                }

                return;
            }

            var member = group.TypeMember!;
            if (member.Text is null)
            {
                Break(token, token);
                if (reportMissing)
                {
                    errors.Add(TokenErrorKind.MissingType, key, token.Path,
                        $"The nearest $type above '{token.Path}', on {GroupName(group)}, is not a string, so the token has no type (spec 5.2.2).");
                }

                return;
            }

            token.Type = member.Text;
            token.TypeMember = member;
            token.TypeSource = TypeSource.Group;
            ReportUnknownType(token, member);
        }

        // Conformance matrix A29: reported for each token whose own or inherited $type names it, never for a reference that
        // takes its target's type, which is reported at the target.
        private void ReportUnknownType(ResolvedToken token, Member type)
        {
            if (!TypeDetermination.IsDefined(type.Text!))
            {
                errors.Add(TokenErrorKind.UnknownType, type.ValueSpan.Start, token.Path,
                    $"The type of '{token.Path}' is not one the DTCG format defines (spec 8), so other tools may reject the file; the token is kept as raw JSON.");
            }
        }

        // T02.4.3, T02.5.3: every reference written in the value, recorded with its span for renames and "used by". A
        // composite's sub-value references come from its type's parser, which applies matrix A18's positions; it lists them
        // only when nothing else is wrong with the value.
        private static void RecordReferences(ResolvedToken token)
        {
            var node = token.Node;
            if (node.Kind == NodeKind.Reference)
            {
                if (node.RefMember is { Text: { } refText } member && PointerSite(refText, member.ValueSpan, string.Empty) is { } site)
                {
                    token.References = [site];
                }

                return;
            }

            if (node.ValueMember is not { } value)
            {
                return;
            }

            if (value.ValueKind == RawValueKind.String)
            {
                if (value.Text is { } text && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
                {
                    token.References = [new ReferenceSite(value.ValueSpan, path, string.Empty, ValueReferenceSyntax.Curly)];
                }

                return;
            }

            if (value.ValueKind == RawValueKind.Object && TryReadRefObject(node.Bytes(value.ValueSpan), value.ValueSpan.Start, out var pointer, out var pointerSpan))
            {
                if (PointerSite(pointer, pointerSpan, string.Empty) is { } site)
                {
                    token.References = [site];
                }

                return;
            }

            var raw = node.RawValue!.Value;
            IReadOnlyList<ValueReference> found;
            var parsed = token.Type switch
            {
                "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(raw, out _, out _, out found),
                "border" => TokenValueParsers.TryParseBorder(raw, out _, out _, out found),
                "transition" => TokenValueParsers.TryParseTransition(raw, out _, out _, out found),
                "shadow" => TokenValueParsers.TryParseShadow(raw, out _, out _, out found),
                "gradient" => TokenValueParsers.TryParseGradient(raw, out _, out _, out found),
                "typography" => TokenValueParsers.TryParseTypography(raw, out _, out _, out found),
                _ => Nothing(out found),
            };

            if (parsed || found.Count == 0)
            {
                return;
            }

            var sites = new List<ReferenceSite>(found.Count);
            foreach (var reference in found)
            {
                var span = new TextSpan(value.ValueSpan.Start + reference.Start, reference.Length);
                if (reference.Syntax == ValueReferenceSyntax.Curly)
                {
                    if (TryReadString(node.Bytes(span), out var text) && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
                    {
                        sites.Add(new ReferenceSite(span, path, reference.Pointer, ValueReferenceSyntax.Curly));
                    }
                }
                else if (TryReadRefObject(node.Bytes(span), span.Start, out var inner, out var innerSpan) && PointerSite(inner, innerSpan, reference.Pointer) is { } site)
                {
                    sites.Add(site);
                }
            }

            token.References = sites;
        }

        // A pointer that names a token, or a place in its value, is recorded under that token's path.
        private static ReferenceSite? PointerSite(string pointer, TextSpan span, string at)
        {
            if (!JsonPointer.TryParse(pointer, out var segments, out _))
            {
                return null;
            }

            var target = JsonPointer.ToTarget(segments);
            return target.Kind is JsonPointerTargetKind.Node or JsonPointerTargetKind.Value
                ? new ReferenceSite(span, target.Path, at, ValueReferenceSyntax.Pointer)
                : null;
        }

        private static void Break(ResolvedToken token, ResolvedToken cause)
        {
            token.IsBroken = true;
            token.BrokenBy ??= cause;
        }

        private static string GroupName(ObjectNode group) =>
            group.Path.Length == 0 ? "the document's root group" : $"the group '{group.Path}'";
    }
}

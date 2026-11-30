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
}

/// <summary>
/// Determines every addressable token's type: its own <c>$type</c>, else the resolved type of the token its whole value
/// aliases, else the nearest group's <c>$type</c> (spec 5.2.2; conformance matrix A05); follows alias chains to the
/// token whose <c>$value</c> they resolve to (spec 7.2.2), and reports what stops one (spec 7.4.5). Never guesses a type
/// from a value.
/// </summary>
/// <remarks>
/// Each token is visited once: a walk follows aliases until it reaches a finished token, a token whose value is not an
/// alias, or a token already on the walk (a cycle), then finishes the walk from its end. Work is linear in the number of
/// tokens, and no recursion depends on the input. Aliases resolve over one document here; the layer merge (F02.8) and
/// <c>$ref</c> pointers (F02.5) extend the same walk.
/// </remarks>
internal static class TokenResolver
{
    private const int NotVisited = 0;
    private const int OnWalk = 1;
    private const int Finished = 2;

    // A cycle's message names this many of its tokens, then how many more: every token of the cycle reports the shared
    // message at its own path, so naming all of them adds nothing and grows with the cycle.
    private const int CycleNamesShown = 10;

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

                RecordReferences(token);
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

    // Every token and group a dot path reaches, tokens in document order: groups are entered, tokens are not (their
    // children are raw, spec 6.1), and superseded duplicates and objects with unaddressable names are skipped.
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

    // T02.4.3: every curly-brace alias in the $value, recorded with its span for renames and "used by", never resolved.
    // A composite's sub-value aliases come from its type's parser, which applies matrix A18's positions; it lists them
    // only when nothing else is wrong with the value.
    private static void RecordReferences(ResolvedToken token)
    {
        if (token.Node.ValueMember is not { } value)
        {
            return;
        }

        if (value.ValueKind == RawValueKind.String)
        {
            if (value.Text is { } text && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
            {
                token.References = [new ReferenceSite(value.ValueSpan, path, string.Empty)];
            }

            return;
        }

        var raw = token.Node.RawValue!.Value;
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
            if (reference.Syntax == ValueReferenceSyntax.Curly
                && TryReadString(raw.Utf8.Span.Slice(reference.Start, reference.Length), out var text)
                && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
            {
                sites.Add(new ReferenceSite(new TextSpan(value.ValueSpan.Start + reference.Start, reference.Length), path, reference.Pointer));
            }
        }

        token.References = sites;
    }

    private static bool Nothing(out IReadOnlyList<ValueReference> found)
    {
        found = [];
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

    private sealed class Walker
    {
        private readonly ResolvedTokens resolved;
        private readonly ErrorCollector errors;
        private readonly List<ResolvedToken> walk = [];

        public Walker(ResolvedTokens resolved, ErrorCollector errors)
        {
            this.resolved = resolved;
            this.errors = errors;
        }

        public void Walk(ResolvedToken start)
        {
            walk.Clear();
            var cycleStart = -1;
            ResolvedToken? after = null;
            for (var token = start; token is not null; token = Link(token))
            {
                if (token.Visit == Finished)
                {
                    after = token;
                    break;
                }

                if (token.Visit == OnWalk)
                {
                    cycleStart = token.WalkIndex;
                    break;
                }

                token.Visit = OnWalk;
                token.WalkIndex = walk.Count;
                walk.Add(token);
            }

            var end = walk.Count;
            if (cycleStart >= 0)
            {
                FinishCycle(cycleStart);
                end = cycleStart;
                after = walk[cycleStart];
            }

            for (var i = end - 1; i >= 0; i--)
            {
                Finish(walk[i], i + 1 < end ? walk[i + 1] : after);
            }
        }

        // The token the whole value aliases; null when the value is not an alias, or when the alias names no token, which
        // is reported here and makes the token broken.
        private ResolvedToken? Link(ResolvedToken token)
        {
            if (token.Node.ValueMember is not { ValueKind: RawValueKind.String, Text: { } text } value)
            {
                return null;
            }

            var kind = AliasSyntax.Parse(text, out var path, out _);
            if (kind == CurlyReferenceKind.NotAReference)
            {
                return null;
            }

            if (kind == CurlyReferenceKind.Reference && resolved.TryGet(path, out var target))
            {
                token.Target = target;
                return target;
            }

            token.HasBrokenAlias = true;
            var at = value.ValueSpan.Start;
            if (kind == CurlyReferenceKind.Invalid)
            {
                token.HasMalformedAlias = true;
                errors.Add(TokenErrorKind.InvalidAliasSyntax, at, token.Path,
                    $"The value of '{token.Path}' is written in braces but is not a valid alias: a dot path of token names, with no empty name, no brace inside, and no name starting with $ except a final $root (spec 7.4.5).");
            }
            else if (resolved.FindGroup(path) is { } group)
            {
                var root = group.FindChild("$root") is { Kind: not NodeKind.Group } ? $" To alias its root token, write {{{path.Text}.$root}} (spec 6.2)." : string.Empty;
                errors.Add(TokenErrorKind.AliasToGroup, at, token.Path,
                    $"The alias in '{token.Path}' names the group '{path.Text}'; an alias can only name a token (spec 7.1.1).{root}");
            }
            else
            {
                errors.Add(TokenErrorKind.MissingAliasTarget, at, token.Path,
                    $"The alias in '{token.Path}' names '{path.Text}', which is not a token in the document (spec 7.4.5).");
            }

            return null;
        }

        // Spec 7.2.3: every token in the cycle is reported, each message naming the whole cycle. One message is shared, so
        // a cycle of n tokens costs memory linear in n.
        private void FinishCycle(int cycleStart)
        {
            var entry = walk[cycleStart];
            var length = walk.Count - cycleStart;
            var cycle = new StringBuilder("The alias chain ");
            for (var i = cycleStart; i < walk.Count && i - cycleStart < CycleNamesShown; i++)
            {
                cycle.Append(walk[i].Path).Append(" -> ");
            }

            if (length > CycleNamesShown)
            {
                cycle.Append("... (").Append((length - CycleNamesShown).ToString(CultureInfo.InvariantCulture)).Append(" more) -> ");
            }

            var message = cycle.Append(entry.Path).Append(" is circular, so none of its tokens has a value (spec 7.2.3).").ToString();
            for (var i = cycleStart; i < walk.Count; i++)
            {
                var token = walk[i];
                token.Visit = Finished;
                SetOwnType(token);
                token.IsBroken = true;
                token.IsInCycle = true;
                token.BrokenBy = entry;
                errors.Add(TokenErrorKind.CircularAlias, token.Node.ValueMember!.ValueSpan.Start, token.Path, message);
            }

            // An untyped token takes the resolved type of the token it aliases (spec 5.2.2), so types flow backwards round
            // the cycle from its typed tokens; two rounds reach every token.
            for (var step = 0; step < 2 * length; step++)
            {
                var index = length - 1 - (step % length);
                var token = walk[cycleStart + index];
                var next = walk[cycleStart + ((index + 1) % length)];
                if (token.Node.TypeMember is null && token.Type is null && next.Type is not null)
                {
                    token.Type = next.Type;
                    token.TypeMember = next.TypeMember;
                    token.TypeSource = TypeSource.Reference;
                }
            }
        }

        // Types and resolves a token from the next token on its chain (null at the end of the chain).
        private void Finish(ResolvedToken token, ResolvedToken? next)
        {
            token.Visit = Finished;
            if (token.HasBrokenAlias)
            {
                // Spec 5.2.2 takes the target's type only "if the token's value is a reference"; malformed braces name no
                // target, so that token is typed like one with a literal value. Either way it has no value.
                if (token.HasMalformedAlias && token.Node.TypeMember is null)
                {
                    SetGroupType(token, reportMissing: false);
                }
                else
                {
                    SetOwnType(token);
                }

                Break(token, token);
                return;
            }

            if (next is null)
            {
                if (token.Node.TypeMember is not null)
                {
                    SetOwnType(token);
                }
                else
                {
                    SetGroupType(token, reportMissing: true);
                }

                if (!token.IsBroken)
                {
                    token.ValueToken = token;
                }

                return;
            }

            if (token.Node.TypeMember is not null)
            {
                SetOwnType(token);
                if (token.IsBroken)
                {
                    return;
                }
            }
            else
            {
                token.Type = next.Type;
                token.TypeMember = next.TypeMember;
                token.TypeSource = next.Type is null ? TypeSource.None : TypeSource.Reference;
            }

            var at = token.Node.ValueMember!.ValueSpan.Start;
            if (next.IsBroken)
            {
                var cause = next.BrokenBy!;
                // One message per cause: the error's path says which dependent it is, and a long cause name is not copied
                // once per dependent.
                Break(token, cause);
                cause.DependentMessage ??= cause.IsInCycle
                    ? $"This token's alias leads to the circular alias chain at '{cause.Path}', so it has no value either."
                    : $"This token's alias leads to the error at '{cause.Path}', so it has no value either.";
                errors.Add(TokenErrorKind.DependsOnBrokenToken, at, token.Path, cause.DependentMessage);
            }
            else if (token.TypeSource == TypeSource.Explicit && !string.Equals(token.Type, next.Type, StringComparison.Ordinal))
            {
                Break(token, token);
                errors.Add(TokenErrorKind.TypeMismatch, at, token.Path,
                    $"The $type of '{token.Path}' differs from the type of the token its alias names, '{next.Path}' (spec 7.4.5).");
            }
            else
            {
                token.ValueToken = next.ValueToken;
            }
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
                if (!reportMissing)
                {
                    return;
                }

                errors.Add(TokenErrorKind.MissingType, key, token.Path,
                    $"No type can be determined for '{token.Path}': it has no $type, its value is not an alias, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.");
                return;
            }

            var member = group.TypeMember!;
            if (member.Text is null)
            {
                Break(token, token);
                if (!reportMissing)
                {
                    return;
                }

                errors.Add(TokenErrorKind.MissingType, key, token.Path,
                    $"The nearest $type above '{token.Path}', on {GroupName(group)}, is not a string, so the token has no type (spec 5.2.2).");
                return;
            }

            token.Type = member.Text;
            token.TypeMember = member;
            token.TypeSource = TypeSource.Group;
            ReportUnknownType(token, member);
        }

        // Conformance matrix A29: reported for each token whose own or inherited $type names it, never for an alias that
        // takes its target's type, which is reported at the target.
        private void ReportUnknownType(ResolvedToken token, Member type)
        {
            if (!TypeDetermination.IsDefined(type.Text!))
            {
                errors.Add(TokenErrorKind.UnknownType, type.ValueSpan.Start, token.Path,
                    $"The type of '{token.Path}' is not one the DTCG format defines (spec 8), so other tools may reject the file; the token is kept as raw JSON.");
            }
        }

        private static void Break(ResolvedToken token, ResolvedToken cause)
        {
            token.IsBroken = true;
            token.BrokenBy ??= cause;
            token.ValueToken = null;
        }

        private static string GroupName(ObjectNode group) =>
            group.Path.Length == 0 ? "the document's root group" : $"the group '{group.Path}'";
    }
}

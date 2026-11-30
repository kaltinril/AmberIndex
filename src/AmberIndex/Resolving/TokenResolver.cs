using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>The tokens of a resolved document, in document order, and the problems resolution found.</summary>
internal sealed class ResolvedTokens
{
    private readonly Dictionary<string, ResolvedToken> byPath;

    internal ResolvedTokens(List<ResolvedToken> tokens, Dictionary<string, ResolvedToken> byPath, TokenError[] errors)
    {
        Tokens = tokens;
        this.byPath = byPath;
        Errors = Array.AsReadOnly(errors);
    }

    public IReadOnlyList<ResolvedToken> Tokens { get; }

    /// <summary>Gets the problems resolution found, in source order; the document's own load errors are not repeated.</summary>
    public IReadOnlyList<TokenError> Errors { get; }

    public bool TryGet(string path, out ResolvedToken token) => byPath.TryGetValue(path, out token!);
}

/// <summary>
/// Determines every addressable token's type: its own <c>$type</c>, else the resolved type of the token its whole value
/// aliases, else the nearest group's <c>$type</c> (spec 5.2.2; conformance matrix A05), and follows alias chains (spec
/// 7.2.2). Never guesses a type from a value.
/// </summary>
/// <remarks>
/// Each token is visited once: a walk follows aliases until it reaches a finished token, a token whose value is not an
/// alias, or a token already on the walk (a cycle), then finishes the walk from its end. Work is linear in the number of
/// tokens and no recursion depends on the input. Aliases resolve over one document here; the layer merge (F02.8) and
/// <c>$ref</c> pointers (F02.5) extend the same walk.
/// </remarks>
internal static class TokenResolver
{
    private const int NotVisited = 0;
    private const int OnWalk = 1;
    private const int Finished = 2;

    public static ResolvedTokens Resolve(TokenDocument document)
    {
        MemoryMarshal.TryGetArray(document.Source, out var source);
        return Resolve(source.Array!, document.Root, document.IsStrict);
    }

    internal static ResolvedTokens Resolve(byte[] source, ObjectNode? root, bool strict)
    {
        var tokens = new List<ResolvedToken>();
        var byPath = new Dictionary<string, ResolvedToken>(StringComparer.Ordinal);
        var errors = new ErrorCollector(strict);
        if (root is not null)
        {
            Collect(root, tokens, byPath);
            var walk = new List<ResolvedToken>();
            foreach (var token in tokens)
            {
                if (token.Visit == NotVisited)
                {
                    Walk(token, walk, byPath, errors);
                }
            }
        }

        return new ResolvedTokens(tokens, byPath, errors.ToErrors(source, DocumentReader.HasUtf8Bom(source) ? 3 : 0));
    }

    // Every token a dot path reaches, in document order: groups are entered, tokens are not (their children are raw, spec
    // 6.1), and superseded duplicates and objects with unaddressable names are skipped.
    private static void Collect(ObjectNode root, List<ResolvedToken> tokens, Dictionary<string, ResolvedToken> byPath)
    {
        var groups = new List<(ObjectNode Group, int Next)> { (root, 0) };
        while (groups.Count > 0)
        {
            var (group, next) = groups[groups.Count - 1];
            if (next == group.Members.Count)
            {
                groups.RemoveAt(groups.Count - 1);
                continue;
            }

            groups[groups.Count - 1] = (group, next + 1);
            var member = group.Members[next];
            if (member.SupersededBy is not null
                || member.Node is not { HasUnaddressableName: false } child
                || member.Role is not (MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken))
            {
                continue;
            }

            if (child.Kind == NodeKind.Group)
            {
                groups.Add((child, 0));
            }
            else
            {
                var token = new ResolvedToken(child);
                tokens.Add(token);
                byPath.Add(child.Path, token);
            }
        }
    }

    private static void Walk(ResolvedToken start, List<ResolvedToken> walk, Dictionary<string, ResolvedToken> byPath, ErrorCollector errors)
    {
        walk.Clear();
        var cycleStart = -1;
        ResolvedToken? after = null;
        for (var token = start; token is not null; token = Link(token, byPath))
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
            for (var i = cycleStart; i < walk.Count; i++)
            {
                var member = walk[i];
                member.IsBroken = true;
                SetOwnType(member, errors);
                member.Visit = Finished;
            }

            end = cycleStart;
            after = walk[cycleStart];
        }

        for (var i = end - 1; i >= 0; i--)
        {
            Finish(walk[i], i + 1 < end ? walk[i + 1] : after, errors);
        }
    }

    // The token the whole value aliases, or null when the value is not an alias or the alias names no token.
    private static ResolvedToken? Link(ResolvedToken token, Dictionary<string, ResolvedToken> byPath)
    {
        if (token.Node.ValueMember is not { ValueKind: RawValueKind.String, Text: { } text })
        {
            return null;
        }

        var kind = AliasSyntax.Parse(text, out var path, out _);
        if (kind == CurlyReferenceKind.NotAReference)
        {
            return null;
        }

        if (kind == CurlyReferenceKind.Reference && byPath.TryGetValue(path.Text, out var target))
        {
            token.Target = target;
            return target;
        }

        token.HasBrokenAlias = true;
        return null;
    }

    // Types a token from the next token on its chain (null for the end of the chain).
    private static void Finish(ResolvedToken token, ResolvedToken? next, ErrorCollector errors)
    {
        token.Visit = Finished;
        if (token.Node.TypeMember is not null || token.HasBrokenAlias)
        {
            token.IsBroken |= token.HasBrokenAlias;
            SetOwnType(token, errors);
        }
        else if (next is not null)
        {
            token.Type = next.Type;
            token.TypeMember = next.TypeMember;
            token.TypeSource = next.Type is null ? TypeSource.None : TypeSource.Reference;
            token.IsBroken = next.IsBroken;
        }
        else
        {
            SetGroupType(token, errors);
        }
    }

    // The token's own $type; one that is not a string is reported where it is written and leaves the token untyped.
    private static void SetOwnType(ResolvedToken token, ErrorCollector errors)
    {
        if (token.Node.TypeMember is not { } own)
        {
            return;
        }

        if (own.Text is null)
        {
            token.IsBroken = true;
            return;
        }

        token.Type = own.Text;
        token.TypeMember = own;
        token.TypeSource = TypeSource.Explicit;
        ReportUnknownType(token, own, errors);
    }

    private static void SetGroupType(ResolvedToken token, ErrorCollector errors)
    {
        var holder = token.Node.Holder!;
        if (TypeDetermination.DeclaringNode(token.Node) is not { } group)
        {
            token.IsBroken = true;
            errors.Add(TokenErrorKind.MissingType, holder.KeySpan.Start, token.Path,
                $"No type can be determined for '{token.Path}': it has no $type, its value is not an alias, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.");
            return;
        }

        var member = group.TypeMember!;
        if (member.Text is null)
        {
            token.IsBroken = true;
            errors.Add(TokenErrorKind.MissingType, holder.KeySpan.Start, token.Path,
                $"The nearest $type above '{token.Path}', on {GroupName(group)}, is not a string, so the token has no type (spec 5.2.2).");
            return;
        }

        token.Type = member.Text;
        token.TypeMember = member;
        token.TypeSource = TypeSource.Group;
        ReportUnknownType(token, member, errors);
    }

    // Conformance matrix A29: reported for each token whose own or inherited $type names it, never for an alias, whose
    // type is its target's and is reported there.
    private static void ReportUnknownType(ResolvedToken token, Member type, ErrorCollector errors)
    {
        if (!TypeDetermination.IsDefined(type.Text!))
        {
            errors.Add(TokenErrorKind.UnknownType, type.ValueSpan.Start, token.Path,
                $"The type of '{token.Path}' is not one the DTCG format defines (spec 8), so other tools may reject the file; the token is kept as raw JSON.");
        }
    }

    private static string GroupName(ObjectNode group) =>
        group.Path.Length == 0 ? "the document's root group" : $"the group '{group.Path}'";
}

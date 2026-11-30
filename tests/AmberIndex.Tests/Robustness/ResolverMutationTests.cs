using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="TokenResolver"/> (F02.3, F02.4): every mutant of the corpus and of alias-heavy synthetic
/// files that loads also resolves without throwing, answers the same twice and in both modes, and agrees token by token
/// with an independent route, a naive chain follower that re-walks every chain from scratch with a visited set: which
/// tokens are broken, where each chain ends, and each token's type.
/// </summary>
public sealed class ResolverMutationTests
{
    private const int CasesPerSeed = 300;

    private static readonly string[] SyntheticFiles =
    [
        "{\"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{c}\", \"$type\": \"number\"}, \"c\": {\"$value\": 1, \"$type\": \"number\"}, \"g\": {\"$type\": \"number\", \"x\": {\"$value\": \"{a}\"}, \"$root\": {\"$value\": \"{g.x}\"}}, \"y\": {\"$value\": \"{g.$root}\"}}",
        "{\"a\": {\"$value\": \"{b}\"}, \"b\": {\"$value\": \"{a}\"}, \"c\": {\"$value\": \"{a}\"}, \"d\": {\"$value\": \"{d}\"}, \"e\": {\"$value\": \"{c}\", \"$type\": \"number\"}}",
        "{\"g\": {\"t\": {\"$value\": 1, \"$type\": \"number\"}}, \"a\": {\"$value\": \"{g}\"}, \"b\": {\"$value\": \"{nope}\"}, \"c\": {\"$value\": \"{a..b}\"}, \"d\": {\"$value\": \"{g.t}\", \"$type\": \"color\"}, \"e\": {\"$value\": \"{g.t}\", \"$type\": 5}}",
        "{\"$type\": \"dimension\", \"s\": {\"$value\": {\"value\": 1, \"unit\": \"px\"}}, \"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}, \"sh\": {\"$type\": \"shadow\", \"$value\": [{\"color\": \"{c}\", \"offsetX\": \"{s}\", \"offsetY\": \"{s}\", \"blur\": \"{s}\", \"spread\": \"{s}\"}, \"{sh2}\"]}, \"sh2\": {\"$value\": \"{sh}\"}}",
        "{\"t\": {\"$type\": \"boolean\", \"a\": {\"$value\": true}, \"b\": {\"$value\": \"{t.a}\"}, \"c\": {\"$value\": \"{t.b}\", \"$type\": \"string\"}}, \"u\": {\"$type\": [1], \"v\": {\"$value\": 2}}, \"w\": {\"$value\": \"{u.v}\"}}",
    ];

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutants_resolve_like_a_naive_chain_follower_without_throwing(ulong seed)
    {
        var aliases = 0;
        var broken = 0;
        var resolvedTokens = 0;
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, input =>
        {
            var lenient = TokenDocument.Load(input);
            if (lenient.Root is null)
            {
                return false;
            }

            var first = TokenResolver.Resolve(lenient);
            var again = TokenResolver.Resolve(lenient);
            var strict = TokenResolver.Resolve(TokenDocument.Load(input, new TokenLoadOptions { Strict = true }));
            Describe(again).ShouldBe(Describe(first), "a second resolve");
            strict.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ShouldBe(first.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)), "Strict");
            strict.Tokens.Select(Describe).ShouldBe(first.Tokens.Select(Describe), "Strict");

            var oracle = new NaiveResolver(lenient, first);
            var errorPaths = new HashSet<string?>(first.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).Select(e => e.Path), StringComparer.Ordinal);
            var loadErrorPaths = new HashSet<string?>(lenient.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).Select(e => e.Path), StringComparer.Ordinal);
            foreach (var token in first.Tokens)
            {
                var (end, type) = oracle.Resolve(token.Path);
                (token.ValueToken?.Path, token.Type).ShouldBe((end, type), token.Path);
                aliases += token.Target is null ? 0 : 1;
                broken += token.IsBroken ? 1 : 0;
                resolvedTokens += token.IsBroken ? 0 : 1;
                // A broken token reports a resolution error at its path, except one whose own $type is not a string, which
                // the load reports there; a token that is not broken reports none, and names no cause.
                if (token.IsBroken)
                {
                    token.BrokenBy.ShouldNotBeNull(token.Path);
                    (errorPaths.Contains(token.Path)
                        || (token.BrokenBy == token && token.Node.TypeMember is { Text: null } && loadErrorPaths.Contains(token.Path)))
                        .ShouldBeTrue($"{token.Path}: a broken token reports an error at its path");
                }
                else
                {
                    token.BrokenBy.ShouldBeNull(token.Path);
                    errorPaths.ShouldNotContain(token.Path, $"{token.Path}: a token with a value reports no error");
                }
            }

            return true;
        });

        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 10, "mutants that load"),
            () => aliases.ShouldBeGreaterThan(result.Cases / 10, "aliases that name a token"),
            () => broken.ShouldBeGreaterThan(result.Cases / 10, "broken tokens"),
            () => resolvedTokens.ShouldBeGreaterThan(result.Cases / 2, "resolved tokens"));
    }

    private static MutationCase<byte[]> Draw(Mutator mutator)
    {
        var file = mutator.OneIn(2) ? null : mutator.Pick(MutationCorpus.Files);
        var (name, bytes) = file is null
            ? ("synthetic alias file", Encoding.UTF8.GetBytes(mutator.Pick(SyntheticFiles)))
            : (file.Name, file.Bytes);
        var applied = new List<MutationKind>();
        var input = mutator.OneIn(4) ? bytes : mutator.Mutate(bytes, applied);
        return new MutationCase<byte[]>(input, input.Length, name, applied, MutationHarness.ShowBytes);
    }

    private static string Describe(ResolvedToken token) =>
        $"{token.Path} {token.Type} {token.TypeSource} broken={token.IsBroken} end={token.ValueToken?.Path} by={token.BrokenBy?.Path} refs={token.References.Count}";

    private static string Describe(ResolvedTokens resolved) =>
        string.Join("\n", resolved.Tokens.Select(Describe)) + "\n" + string.Join("\n", resolved.Errors.Select(e => $"{e.Kind} {e.Severity} {e.Path} {e.Line}:{e.Column} {e.Message}"));

    // Re-walks every chain from scratch, recursing through FindNode, with no memo: quadratic, but small inputs only.
    private sealed class NaiveResolver
    {
        private readonly TokenDocument document;
        private readonly ResolvedTokens tokens;

        public NaiveResolver(TokenDocument document, ResolvedTokens tokens)
        {
            this.document = document;
            this.tokens = tokens;
        }

        // The path of the token whose $value the chain ends at (null when broken), and the token's type.
        public (string? End, string? Type) Resolve(string path) => (End(path), Type(path, new HashSet<string>(StringComparer.Ordinal)));

        private string? End(string path)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var current = path;
            while (true)
            {
                if (!seen.Add(current))
                {
                    return null;
                }

                var node = Token(current)!;
                if (node.TypeMember is { Text: null })
                {
                    return null;
                }

                var alias = Alias(node, out var invalid);
                if (invalid)
                {
                    return null;
                }

                if (alias is null)
                {
                    return Type(current, new HashSet<string>(StringComparer.Ordinal)) is null ? null : current;
                }

                if (Token(alias) is null)
                {
                    return null;
                }

                if (node.TypeMember is { Text: { } own } && !string.Equals(own, Type(alias, new HashSet<string>(StringComparer.Ordinal)), StringComparison.Ordinal))
                {
                    return null;
                }

                current = alias;
            }
        }

        private string? Type(string path, HashSet<string> seen)
        {
            if (!seen.Add(path) || Token(path) is not { } node)
            {
                return null;
            }

            if (node.TypeMember is { } own)
            {
                return own.Text;
            }

            // Malformed braces name no target, so the token is typed like one with a literal value.
            var alias = Alias(node, out _);
            if (alias is not null)
            {
                return Token(alias) is null ? null : Type(alias, seen);
            }

            // The nearest group's $type, found here without TypeDetermination, so that rule is checked too.
            for (var group = node.Parent; group is not null; group = group.Parent)
            {
                if (group.TypeMember is { } type)
                {
                    return type.Text;
                }
            }

            return null;
        }

        private ObjectNode? Token(string path) =>
            tokens.TryGet(path, out _) && document.FindNode(path) is { Kind: not NodeKind.Group } node ? node : null;

        private static string? Alias(ObjectNode node, out bool invalid)
        {
            invalid = false;
            if (node.ValueMember is not { ValueKind: RawValueKind.String, Text: { } text })
            {
                return null;
            }

            switch (AliasSyntax.Parse(text, out var path, out _))
            {
                case CurlyReferenceKind.Reference:
                    return path.Text;
                case CurlyReferenceKind.Invalid:
                    invalid = true;
                    return null;
                default:
                    return null;
            }
        }
    }
}

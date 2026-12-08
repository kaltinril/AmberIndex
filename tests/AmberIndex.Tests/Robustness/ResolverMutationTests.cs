using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Values;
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

    // Every fixture but the edit before/after pairs: those are pairs of one small file, not independent token files, and
    // their many near-copies would skew the seeded draws towards a few tokens per case.
    private static readonly IReadOnlyList<NamedBytes> TokenFiles =
        MutationCorpus.Files.Where(file => !file.Name.StartsWith("Edits/", StringComparison.Ordinal)).ToList();

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutants_resolve_like_a_naive_chain_follower_without_throwing(ulong seed)
    {
        var aliases = 0;
        var broken = 0;

        // Cases, not tokens: one large corpus file holds more tokens than every other case together, so token counts
        // swing with whichever files the fixed seeds draw, and adding a fixture shifts that.
        var withTokens = 0;
        var readable = 0;
        var compared = 0;
        var resolved = 0;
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
            // Strict adds only LegacyValueForm, for a "#rrggbb" or "#rrggbbaa" color, which the lenient mode does not report.
            var lenientFindings = first.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column)).ToList();
            strict.Errors.Select(e => (e.Kind, e.Path, e.Line, e.Column))
                .Where(e => e.Kind != TokenErrorKind.LegacyValueForm || lenientFindings.Contains(e))
                .ShouldBe(lenientFindings, "Strict");
            strict.Tokens.Select(Describe).ShouldBe(first.Tokens.Select(Describe), "Strict");

            // The naive route reads written paths only; $extends (inherited paths, types from a target) is left to the unit
            // tests, so a document using it is compared on its own invariants alone.
            var oracle = UsesExtends(lenient.Root) ? null : new NaiveResolver(lenient, first);
            var errorPaths = new HashSet<string?>(first.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).Select(e => e.Path), StringComparer.Ordinal);
            var pathLimit = first.Errors.Any(e => e.Kind == TokenErrorKind.ExtendsTooLarge);
            var loadErrorPaths = new HashSet<string?>(lenient.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).Select(e => e.Path), StringComparer.Ordinal);
            var comparedHere = false;
            var resolvedHere = false;
            foreach (var token in first.Tokens)
            {
                var (skip, end, type) = oracle?.Resolve(token.Path) ?? (true, null, null);
                if (!skip)
                {
                    (token.ValueToken?.Path, token.Type).ShouldBe((end, type), token.Path);
                    comparedHere = true;
                }

                aliases += token.Target is null ? 0 : 1;
                broken += token.IsBroken ? 1 : 0;
                resolvedHere |= !token.IsBroken;
                // A broken token reports a resolution error at its path, except one with a problem of its own the load reports
                // there (its own $type not a string, $ref beside $value, children beside $value, an escaped unpaired
                // surrogate; the resolver breaks those without a second report) and an inherited copy past the path limit
                // (ExtendsTooLarge says so once). A token that is not broken names no cause and reports no error.
                if (token.IsBroken)
                {
                    token.BrokenBy.ShouldNotBeNull(token.Path);
                    (errorPaths.Contains(token.Path)
                        || (token.BrokenBy == token && loadErrorPaths.Contains(token.Path))
                        || (token.IsInherited && pathLimit))
                        .ShouldBeTrue($"{token.Path}: a broken token reports an error at its path");
                }
                else
                {
                    token.BrokenBy.ShouldBeNull(token.Path);
                    first.Errors.Where(e => e.Severity == TokenErrorSeverity.Error && e.Path == token.Path)
                        .ShouldBeEmpty($"{token.Path}: a token with a value reports no error");
                }
            }

            if (first.Tokens.Count > 0)
            {
                withTokens++;
                readable += oracle is null ? 0 : 1;
                compared += comparedHere ? 1 : 0;
                resolved += resolvedHere ? 1 : 0;
            }

            return true;
        });

        // Measured over the fixed seeds and five more seed sets (the lowest share seen): about 95% of loaded mutants hold a
        // token, the naive route reads about 95% of those and compares a token in every one it reads, and 62% resolve a token.
        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 10, "mutants that load"),
            () => aliases.ShouldBeGreaterThan(result.Cases / 10, "aliases that name a token"),
            () => broken.ShouldBeGreaterThan(result.Cases / 10, "broken tokens"),
            () => withTokens.ShouldBeGreaterThan(result.Accepted / 2, "loaded mutants that hold a token"),
            () => readable.ShouldBeGreaterThan(withTokens / 2, "cases the naive route reads"),
            () => compared.ShouldBeGreaterThanOrEqualTo(readable - (readable / 10), "cases it reads where it compares a token"),
            () => resolved.ShouldBeGreaterThan(withTokens / 4, "cases with a resolved token"));
    }

    private static bool UsesExtends(ObjectNode root)
    {
        var open = new Stack<ObjectNode>();
        open.Push(root);
        while (open.Count > 0)
        {
            var group = open.Pop();
            if (group.ExtendsMember is not null)
            {
                return true;
            }

            foreach (var member in group.Members)
            {
                if (member.Node is { Kind: NodeKind.Group } child)
                {
                    open.Push(child);
                }
            }
        }

        return false;
    }

    private static MutationCase<byte[]> Draw(Mutator mutator)
    {
        var file = mutator.OneIn(2) ? null : mutator.Pick(TokenFiles);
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

    // Re-walks every chain from scratch, recursing through FindNode, with no memo: quadratic, but small inputs only. It
    // follows aliases and pointers to a whole token ($ref objects read with JsonDocument); a chain through a pointer into a
    // value is left to the unit tests, so such a token is skipped.
    private sealed class NaiveResolver
    {
        private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 128 };

        private readonly TokenDocument document;
        private readonly ResolvedTokens tokens;
        private bool skipped;

        public NaiveResolver(TokenDocument document, ResolvedTokens tokens)
        {
            this.document = document;
            this.tokens = tokens;
        }

        private enum Shape
        {
            Literal,
            Reference,
            Malformed,
            Unresolvable,
            RefAndValue,
            IntoValue,
        }

        // The path of the token whose $value the chain ends at (null when broken), and the token's type; Skip when the
        // chain uses a pointer into a value.
        public (bool Skip, string? End, string? Type) Resolve(string path)
        {
            skipped = false;
            var end = End(path);
            var type = Type(path, new HashSet<string>(StringComparer.Ordinal));
            return (skipped, end, type);
        }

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
                if (node.TypeMember is { Text: null } || HoldsChildren(node))
                {
                    return null;
                }

                switch (Reference(node, out var target))
                {
                    case Shape.Literal:
                        return Type(current, new HashSet<string>(StringComparer.Ordinal)) is { } type && Fits(node, type) ? current : null;
                    case Shape.IntoValue:
                        skipped = true;
                        return null;
                    case Shape.Reference:
                        if (Token(target!) is null)
                        {
                            return null;
                        }

                        if (node.TypeMember is { Text: { } own } && !string.Equals(own, Type(target!, new HashSet<string>(StringComparer.Ordinal)), StringComparison.Ordinal))
                        {
                            return null;
                        }

                        current = target!;
                        break;
                    default:
                        return null;
                }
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

            // Spec 6.1 and matrix A21: a token holding children has no value, so its $value or $ref names no target and, like
            // $ref beside $value, it takes the nearest group's $type. The spec gives such a token no type rule of its own.
            string? target = null;
            switch (HoldsChildren(node) ? Shape.Malformed : Reference(node, out target))
            {
                case Shape.Reference:
                    return Token(target!) is null ? null : Type(target!, seen);
                case Shape.Unresolvable:
                    return null;
            }

            // A literal, malformed references (which name no target) and a pointer into a value (which supplies no type)
            // take the nearest group's $type, found here without TypeDetermination, so that rule is checked too.
            for (var group = node.Parent; group is not null; group = group.Parent)
            {
                if (group.TypeMember is { } type)
                {
                    return type.Text;
                }
            }

            return null;
        }

        // Spec 8.7 and matrix A22, A30: no official type takes null, and a number is a JSON number with a finite double. A Phase 10
        // typed value parses, or fails only with a Violation that keeps it raw (an unknown unit); one that needs a {"$ref"}
        // inside it substituted is left to the unit tests, so such a token is skipped.
        private bool Fits(ObjectNode node, string type)
        {
            var value = node.ValueMember!;
            if (value.ValueKind == RawValueKind.Null)
            {
                return !TypeDetermination.IsDefined(type);
            }

            // A string for a color, dimension or duration is read in the pre-2025.10 form or kept raw with a warning; only a
            // number in that form beyond double breaks the token (matrix A27).
            if (value.ValueKind == RawValueKind.String && type is "color" or "dimension" or "duration")
            {
                var text = node.Raw(value.ValueSpan, value.ValueKind, type);
                return type == "color" || (type == "dimension"
                    ? TokenValueParsers.TryParseDimension(text, out _, out var dimensionError) || dimensionError != ValueParseError.NumberOutOfRange
                    : TokenValueParsers.TryParseDuration(text, out _, out var durationError) || durationError != ValueParseError.NumberOutOfRange);
            }

            var raw = node.Raw(value.ValueSpan, value.ValueKind, type);
            ValueParseError error;
            var parsed = type switch
            {
                "number" => value.ValueKind == RawValueKind.Number && AmberIndex.Internal.Numbers.JsonNumber.TryParseDouble(raw.Utf8.Span, out _),
                "color" => TokenValueParsers.TryParseColor(raw, out _, out error) || error == ValueParseError.UnknownColorSpace
                    || Skip(error == ValueParseError.UnresolvedReference),
                "strokeStyle" => Composite(TokenValueParsers.TryParseStrokeStyle(raw, out _, out error, out _), error),
                "border" => Composite(TokenValueParsers.TryParseBorder(raw, out _, out error, out _), error),
                "transition" => Composite(TokenValueParsers.TryParseTransition(raw, out _, out error, out _), error),
                "shadow" => Composite(TokenValueParsers.TryParseShadow(raw, out _, out error, out _), error),
                "gradient" => Composite(TokenValueParsers.TryParseGradient(raw, out _, out error, out _), error),
                "typography" => Composite(TokenValueParsers.TryParseTypography(raw, out _, out error, out _), error),
                "cubicBezier" => TokenValueParsers.TryParseCubicBezier(raw, out _, out error) || Skip(error == ValueParseError.UnresolvedReference),
                "dimension" => TokenValueParsers.TryParseDimension(raw, out _, out error) || error == ValueParseError.UnknownUnit
                    || Skip(error == ValueParseError.UnresolvedReference),
                "duration" => TokenValueParsers.TryParseDuration(raw, out _, out error) || error == ValueParseError.UnknownUnit
                    || Skip(error == ValueParseError.UnresolvedReference),
                "fontFamily" => TokenValueParsers.TryParseFontFamily(raw, out _, out error) || Skip(error == ValueParseError.UnresolvedReference),
                "fontWeight" => TokenValueParsers.TryParseFontWeight(raw, out _, out error) || Skip(error == ValueParseError.UnresolvedReference),
                _ => true,
            };

            return parsed;
        }

        // A composite with a value: parsed (warnings keep it raw or typed, never broken), or kept raw for a later spec's
        // unit or color space; one whose references need substituting is left to the unit tests.
        private bool Composite(bool parsed, ValueParseError error) =>
            parsed || error is ValueParseError.UnknownUnit or ValueParseError.UnknownColorSpace || Skip(error == ValueParseError.UnresolvedReference);

        private bool Skip(bool skip)
        {
            skipped |= skip;
            return false;
        }

        private static bool HoldsChildren(ObjectNode node) =>
            node.Members.Any(m => m.SupersededBy is null && m.Node is not null
                && m.Role is MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject);

        private ObjectNode? Token(string path) =>
            tokens.TryGet(path, out _) && document.FindNode(path) is { Kind: not NodeKind.Group } node ? node : null;

        private static Shape Reference(ObjectNode node, out string? target)
        {
            target = null;
            if (node.Kind == NodeKind.Reference)
            {
                return node.RefText is { } refText ? Pointer(refText, out target) : Shape.Unresolvable;
            }

            if (node.RefMember is not null)
            {
                return Shape.RefAndValue;
            }

            var value = node.ValueMember!;
            if (value is { ValueKind: RawValueKind.String, Text: { } text })
            {
                switch (AliasSyntax.Parse(text, out var path, out _))
                {
                    case CurlyReferenceKind.Reference:
                        target = path.Text;
                        return Shape.Reference;
                    case CurlyReferenceKind.Invalid:
                        return Shape.Malformed;
                }

                return Shape.Literal;
            }

            if (value.ValueKind == RawValueKind.Object)
            {
                using var json = JsonDocument.Parse(node.RawValue!.Value.Utf8, Lenient);
                var members = json.RootElement.EnumerateObject().ToArray();
                if (members.Length == 1 && Decoded(() => members[0].Name) == "$ref" && members[0].Value.ValueKind == JsonValueKind.String)
                {
                    return Decoded(() => members[0].Value.GetString()) is { } pointer ? Pointer(pointer, out target) : Shape.Literal;
                }
            }

            return Shape.Literal;
        }

        // As in the library (JsonStrings), a string with an escaped unpaired surrogate is no text: as a name it equals
        // nothing, so the object is no {"$ref"} object, and as a pointer it names nothing, so the value stays a literal.
        // JsonElement throws reading such a string.
        private static string? Decoded(Func<string?> read)
        {
            try
            {
                return read();
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        private static Shape Pointer(string pointer, out string? target)
        {
            target = null;
            if (!JsonPointer.TryParse(pointer, out var segments, out var error))
            {
                return error == PathSyntaxError.ExternalReference ? Shape.Unresolvable : Shape.Malformed;
            }

            var named = JsonPointer.ToTarget(segments);
            if (named.Kind == JsonPointerTargetKind.Node || (named.Kind == JsonPointerTargetKind.Value && named.Tail.Count == 0))
            {
                target = named.Path.Text;
                return Shape.Reference;
            }

            return named.Kind == JsonPointerTargetKind.Value ? Shape.IntoValue : Shape.Unresolvable;
        }
    }
}

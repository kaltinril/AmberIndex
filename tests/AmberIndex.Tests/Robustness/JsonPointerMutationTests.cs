using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="JsonPointer"/> (T13.3.1): <c>$ref</c> strings, paths and names from the fixtures plus
/// synthetic pointers, mutated at the UTF-16 level. <see cref="JsonPointer.TryParse"/> and
/// <see cref="JsonPointer.ToTarget"/> never throw, answer the same twice, and agree with independent routes: re-escaping
/// the parsed tokens rebuilds the input exactly (RFC 6901), a rejected pointer is rejected for the reason its text shows,
/// and a node target's path equals the path parsed from the tokens joined with dots.
/// </summary>
public sealed class JsonPointerMutationTests
{
    private const int CasesPerSeed = 1500;

    // A '~' not followed by '0' or '1' (RFC 6901 section 3).
    private static readonly Regex BadEscape = new("~(?![01])", RegexOptions.CultureInvariant);

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_pointers_never_throw_and_re_escape_to_the_same_text(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, text =>
        {
            var parsed = JsonPointer.TryParse(text, out var tokens, out var error);
            JsonPointer.TryParse(text, out var again, out var againError).ShouldBe(parsed, "TryParse twice");
            again.ShouldBe(tokens);
            againError.ShouldBe(error);

            if (parsed)
            {
                error.ShouldBe(PathSyntaxError.None);
                ("#/" + string.Join("/", tokens.Select(Escape))).ShouldBe(text, "the tokens re-escaped (RFC 6901)");
                return true;
            }

            tokens.ShouldBeEmpty();
            error.ShouldBe(ExpectedError(text), "the reason the text shows");
            return false;
        });

        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 50),
            () => result.Rejected.ShouldBeGreaterThan(result.Cases / 20));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_reference_tokens_map_to_targets_consistent_with_token_paths(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, text =>
        {
            // The parsed tokens when the pointer is well formed, and the raw '/'-split text either way, so ToTarget also
            // sees token lists TryParse would never produce.
            var accepted = JsonPointer.TryParse(text, out var tokens, out _);
            if (accepted)
            {
                CheckTarget(tokens);
            }

            CheckTarget(text.Split('/'));
            return accepted && JsonPointer.ToTarget(tokens).Kind != JsonPointerTargetKind.Unaddressable;
        });

        result.Accepted.ShouldBeGreaterThan(result.Cases / 100);
    }

    private static void CheckTarget(IReadOnlyList<string> tokens)
    {
        var target = JsonPointer.ToTarget(tokens);
        var again = JsonPointer.ToTarget(tokens);
        again.Kind.ShouldBe(target.Kind, "ToTarget twice");
        again.Path.ShouldBe(target.Path);
        again.Tail.ShouldBe(target.Tail);
        again.Error.ShouldBe(target.Error);
        again.Prefix.ShouldBe(target.Prefix);

        // The path part runs up to the first '$' member other than $root.
        var pathCount = 0;
        while (pathCount < tokens.Count && !(tokens[pathCount].StartsWith("$", StringComparison.Ordinal) && tokens[pathCount] != "$root"))
        {
            pathCount++;
        }

        var pathTokens = tokens.Take(pathCount).ToArray();
        var pathOk = TokenPath.TryCreate(pathTokens, pathCount, out var path, out var pathError);
        switch (target.Kind)
        {
            case JsonPointerTargetKind.Node:
                pathCount.ShouldBe(tokens.Count, "a node pointer has no '$' member");
                pathOk.ShouldBeTrue();
                target.Path.ShouldBe(path);
                target.Path.GetSegments().ShouldBe(tokens, "a node's segments are the tokens");
                target.Tail.ShouldBeEmpty();
                target.Error.ShouldBe(PathSyntaxError.None);

                // The independent route: the same tokens as dot text, when no token holds a dot.
                if (tokens.All(token => token.IndexOf('.') < 0))
                {
                    TokenPath.TryParse(string.Join(".", tokens), out var dotted).ShouldBeTrue("the tokens as dot text");
                    dotted.ShouldBe(target.Path, "the tokens as dot text");
                }

                break;
            case JsonPointerTargetKind.Value:
                pathCount.ShouldBeGreaterThan(0);
                pathCount.ShouldBeLessThan(tokens.Count);
                tokens[pathCount].ShouldBe("$value");
                pathOk.ShouldBeTrue();
                target.Path.ShouldBe(path);
                target.Tail.ShouldBe(tokens.Skip(pathCount + 1).ToArray(), "the tokens after $value");
                target.Error.ShouldBe(PathSyntaxError.None);
                break;
            case JsonPointerTargetKind.Metadata:
                pathCount.ShouldBeLessThan(tokens.Count, "a metadata pointer has a '$' member");
                (pathCount == 0 || tokens[pathCount] != "$value").ShouldBeTrue("a token's $value is a Value target");
                if (pathCount > 0)
                {
                    pathOk.ShouldBeTrue();
                }

                target.Path.ShouldBe(pathCount == 0 ? default : path, "the metadata member's owner");
                target.Tail.ShouldBeEmpty();
                target.Error.ShouldBe(PathSyntaxError.None);
                break;
            case JsonPointerTargetKind.Unaddressable:
                pathOk.ShouldBeFalse("an unaddressable pointer's path part is not a token path");
                target.Error.ShouldBe(pathError);
                target.Path.ShouldBe(default(TokenPath));
                var prefix = target.Prefix.GetSegments();
                prefix.Count.ShouldBeLessThanOrEqualTo(pathCount);
                prefix.ShouldBe(tokens.Take(prefix.Count).ToArray(), "the prefix is a leading run of the tokens");
                break;
            default:
                throw new ShouldAssertException($"Unknown target kind {target.Kind}.");
        }
    }

    // Half the seeds are turned into pointers first (a.b.c into #/a/b/c), since most of the text pool is names and paths.
    private static MutationCase<string> Draw(Mutator mutator)
    {
        var source = mutator.Pick(MutationCorpus.Texts);
        if (!source.StartsWith("#", StringComparison.Ordinal) && mutator.OneIn(2))
        {
            source = "#/" + source.Replace("~", "~0").Replace("/", "~1").Replace('.', '/') + (mutator.OneIn(3) ? "/$value" : string.Empty);
        }

        var applied = new List<MutationKind>();
        var text = mutator.OneIn(16) ? source : mutator.Mutate(source, applied);
        return new MutationCase<string>(text, text.Length, MutationHarness.ShowText(source), applied, MutationHarness.ShowText);
    }

    private static string Escape(string token) => token.Replace("~", "~0").Replace("/", "~1");

    private static PathSyntaxError ExpectedError(string text) =>
        text.Length == 0 ? PathSyntaxError.Empty
        : text[0] != '#' ? PathSyntaxError.ExternalReference
        : text.Length == 1 ? PathSyntaxError.WholeDocumentPointer
        : text[1] != '/' ? PathSyntaxError.MissingPointerPrefix
        : BadEscape.IsMatch(text) ? PathSyntaxError.InvalidPointerEscape
        : PathSyntaxError.None;
}

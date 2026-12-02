using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="TokenPath"/> parsing and <see cref="AliasSyntax"/> (T13.3.1): member names, string values
/// and token paths from the fixtures, plus synthetic paths and aliases, mutated at the UTF-16 level (lone surrogates
/// included). No parse may throw for a non-null string, each must give the same answer twice and through every overload,
/// and a path parsed from dot text must equal the path built by <see cref="TokenPath.TryCreate"/> from its segments.
/// </summary>
public sealed class TokenPathMutationTests
{
    private const int CasesPerSeed = 1500;

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_paths_never_throw_and_agree_across_every_overload(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, text =>
        {
            var parsed = TokenPath.TryParse(text, out var path, out var error);
            TokenPath.TryParse(text, out var again, out var againError).ShouldBe(parsed, "TryParse twice");
            again.ShouldBe(path);
            againError.ShouldBe(error);
            TokenPath.TryParse(text, out var publicPath).ShouldBe(parsed, "public TryParse");
            publicPath.ShouldBe(path);
            TokenPath.TryParse(text.AsSpan(), out var spanPath, out var spanError).ShouldBe(parsed, "span TryParse");
            spanPath.ShouldBe(path);
            spanError.ShouldBe(error);

            if (!parsed)
            {
                path.ShouldBe(default(TokenPath));
                error.ShouldNotBe(PathSyntaxError.None);
                return false;
            }

            error.ShouldBe(PathSyntaxError.None);
            path.Text.ShouldBe(text, "a parsed path is its text");
            path.ToString().ShouldBe(text);
            path.GetSegments().ShouldBe(text.Split('.'), "segments are the text split on '.'");
            var enumerated = new List<string>();
            foreach (var segment in path.Segments)
            {
                enumerated.Add(segment.ToString());
            }

            enumerated.ShouldBe(path.GetSegments());
            return true;
        });

        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 20),
            () => result.Rejected.ShouldBeGreaterThan(result.Cases / 20));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_paths_parse_the_same_from_dot_text_and_from_segments(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, text =>
        {
            var parsed = TokenPath.TryParse(text, out var path, out var error);
            if (text.Length == 0)
            {
                error.ShouldBe(PathSyntaxError.Empty);
                return false;
            }

            // The independent route: split first, check each segment on its own, join.
            var segments = text.Split('.');
            TokenPath.TryCreate(segments, segments.Length, out var created, out var createError).ShouldBe(parsed, "TryCreate from the segments");
            createError.ShouldBe(error, "TryCreate from the segments");
            created.ShouldBe(path, "TryCreate from the segments");
            if (parsed)
            {
                created.GetHashCode().ShouldBe(path.GetHashCode());
            }

            // Each segment against the name rules, read straight from spec 5.1.1: never empty, no leading '$' (except a
            // final $root), no '{', '}' or '.'.
            for (var i = 0; i < segments.Length; i++)
            {
                var isName = TokenPath.IsValidName(segments[i].AsSpan(), out var nameError);
                isName.ShouldBe(IsSpecName(segments[i]), $"IsValidName(\"{segments[i]}\")");
                if (!isName && nameError == PathSyntaxError.None)
                {
                    throw new ShouldAssertException($"IsValidName(\"{segments[i]}\") failed with no error");
                }
            }

            parsed.ShouldBe(segments.Select((s, i) => IsSpecName(s) || (s == "$root" && i == segments.Length - 1)).All(ok => ok), "the spec's name rules");
            return parsed;
        });

        result.Accepted.ShouldBeGreaterThan(result.Cases / 20);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_aliases_never_throw_and_parse_like_the_path_inside_the_braces(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, text =>
        {
            var kind = AliasSyntax.Parse(text, out var path, out var error);
            AliasSyntax.Parse(text, out var again, out var againError).ShouldBe(kind, "Parse twice");
            again.ShouldBe(path);
            againError.ShouldBe(error);
            TokenPath.TryParseAlias(text, out var publicPath).ShouldBe(kind == CurlyReferenceKind.Reference, "TryParseAlias");
            publicPath.ShouldBe(path);

            var braced = text.Length >= 2 && text[0] == '{' && text[text.Length - 1] == '}';
            if (!braced)
            {
                kind.ShouldBe(CurlyReferenceKind.NotAReference);
                path.ShouldBe(default(TokenPath));
                error.ShouldBe(PathSyntaxError.None);
            }
            else
            {
                var inner = text.Substring(1, text.Length - 2);
                var isPath = TokenPath.TryParse(inner, out var innerPath, out var innerError);
                kind.ShouldBe(isPath ? CurlyReferenceKind.Reference : CurlyReferenceKind.Invalid, "the path inside the braces");
                path.ShouldBe(innerPath);
                error.ShouldBe(innerError);
            }

            // Wrapping any text in braces makes a reference exactly when the text is a path.
            var wrapped = AliasSyntax.Parse("{" + text + "}", out var wrappedPath, out var wrappedError);
            var textIsPath = TokenPath.TryParse(text, out var textPath, out var textError);
            wrapped.ShouldBe(textIsPath ? CurlyReferenceKind.Reference : CurlyReferenceKind.Invalid, "the text wrapped in braces");
            wrappedPath.ShouldBe(textPath);
            wrappedError.ShouldBe(textError);
            return kind == CurlyReferenceKind.Reference;
        });

        // About 2% of mutants are still well-formed aliases; the floor only proves the run reached the Reference branch.
        result.Accepted.ShouldBeGreaterThan(result.Cases / 100);
    }

    private static MutationCase<string> Draw(Mutator mutator)
    {
        var source = mutator.Pick(MutationCorpus.Texts);
        var applied = new List<MutationKind>();
        var text = mutator.OneIn(16) ? source : mutator.Mutate(source, applied);
        return new MutationCase<string>(text, text.Length, MutationHarness.ShowText(source), applied, MutationHarness.ShowText);
    }

    private static bool IsSpecName(string name) =>
        name.Length > 0 && name[0] != '$' && name.IndexOf('{') < 0 && name.IndexOf('}') < 0 && name.IndexOf('.') < 0;
}

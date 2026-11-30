using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AmberIndex.Tests.Support;
using AmberIndex.Writing;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="DocumentFormatting.Infer"/> (F03.4) over mutants of every corpus file: inference never
/// throws, every inferred string is whitespace or the colon spacing a file can hold, and every object and array of a file
/// that loads (each start a reference <see cref="Utf8JsonReader"/> reports) can be asked where its next member goes.
/// </summary>
public sealed class FormattingMutationTests
{
    private const int CasesPerSeed = 300;

    private static readonly TokenErrorKind[] DocumentKinds =
    [
        TokenErrorKind.MalformedJson, TokenErrorKind.MissingRootValue, TokenErrorKind.InvalidUtf8,
        TokenErrorKind.UnsupportedEncoding, TokenErrorKind.NestingTooDeep,
    ];

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    public static TheoryData<string> FixtureNames => new(Fixture.Names);

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Every_fixture_infers_a_profile_and_answers_for_every_container(string name)
    {
        Check(Fixture.ReadBytes(name)).ShouldBeTrue("the fixture loads");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_files_never_throw_and_loadable_containers_answer(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, Check);

        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(0),
            () => result.Rejected.ShouldBeGreaterThan(0));
    }

    private static bool Check(byte[] source)
    {
        var formatting = DocumentFormatting.Infer(source);
        var profile = formatting.Profile;
        Problem(profile.IndentUnit, string.Empty, profile.InlineGap, profile.Newline, profile.NameSeparator).ShouldBeNull("the document profile");

        var loads = !TokenDocument.Load(source).Errors.Any(e => DocumentKinds.Contains(e.Kind));
        if (!loads)
        {
            return false;
        }

        var starts = ContainerStarts(source);
        starts.ShouldNotBeEmpty();
        foreach (var start in starts)
        {
            // Checked by hand and asserted only on failure: a large file has thousands of containers.
            var insertion = formatting.ForInsertion(start);
            var problem = Problem(insertion.MemberIndent, insertion.ClosingIndent, insertion.InlineGap, insertion.Newline, insertion.NameSeparator);
            if (problem is not null)
            {
                problem.ShouldBeNull($"the container at byte {start}");
            }
        }

        return true;
    }

    // Every object and array start a reference reader reports, as offsets into the source with any BOM counted.
    private static List<int> ContainerStarts(byte[] source)
    {
        var contentStart = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;
        var reader = new Utf8JsonReader(new ReadOnlySpan<byte>(source, contentStart, source.Length - contentStart), new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            MaxDepth = 1 << 20,
        });
        var starts = new List<int>();
        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                starts.Add(contentStart + (int)reader.TokenStartIndex);
            }
        }

        return starts;
    }

    // What is wrong with an inferred style, or null: indents and gaps are spaces and tabs, the newline is one of the three
    // JSON line breaks, and the separator is spaces and tabs around one colon.
    private static string? Problem(string memberIndent, string closingIndent, string inlineGap, string newline, string separator)
    {
        foreach (var (name, text) in new[] { ("indent", memberIndent), ("closing indent", closingIndent), ("inline gap", inlineGap) })
        {
            if (!IsBlank(text))
            {
                return $"{name} \"{text}\" is not spaces and tabs";
            }
        }

        if (newline is not ("\n" or "\r\n" or "\r"))
        {
            return $"newline \"{newline}\" is not a line break";
        }

        var colon = separator.IndexOf(':');
        if (colon < 0 || colon != separator.LastIndexOf(':') || !IsBlank(separator.Remove(colon, 1)))
        {
            return $"separator \"{separator}\" is not one colon with spaces and tabs";
        }

        return null;
    }

    private static bool IsBlank(string text)
    {
        foreach (var c in text)
        {
            if (c is not (' ' or '\t'))
            {
                return false;
            }
        }

        return true;
    }

    private static MutationCase<byte[]> Draw(Mutator mutator)
    {
        var file = mutator.Pick(MutationCorpus.Files);
        var applied = new List<MutationKind>();
        var input = mutator.OneIn(4) ? file.Bytes : mutator.Mutate(file.Bytes, applied);
        return new MutationCase<byte[]>(input, input.Length, file.Name, applied, MutationHarness.ShowBytes);
    }
}

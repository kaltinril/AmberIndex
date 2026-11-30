using System.Collections.Generic;
using System.Linq;
using AmberIndex.Tests.Support;
using AmberIndex.Writing;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="DocumentFormatting.Infer"/> (F03.4) over mutants of every corpus file: inference never
/// throws, every inferred string is whitespace or the colon spacing a file can hold, and the root object of every file
/// that loads can be asked where its next member goes.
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
    public void Every_fixture_infers_a_profile_and_answers_for_its_root(string name)
    {
        Check(Fixture.ReadBytes(name)).ShouldBeTrue("the fixture loads");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_files_never_throw_and_loadable_roots_answer(ulong seed)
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
        ShouldBeIndent(profile.IndentUnit);
        ShouldBeIndent(profile.InlineGap);
        new[] { "\n", "\r\n", "\r" }.ShouldContain(profile.Newline);
        profile.NameSeparator.Count(c => c == ':').ShouldBe(1);
        ShouldBeIndent(profile.NameSeparator.Replace(":", string.Empty));

        var loads = !TokenDocument.Load(source).Errors.Any(e => DocumentKinds.Contains(e.Kind));
        if (!loads)
        {
            return false;
        }

        var insertion = formatting.ForInsertion(RootOffset(source));
        ShouldBeIndent(insertion.MemberIndent);
        ShouldBeIndent(insertion.ClosingIndent);
        ShouldBeIndent(insertion.InlineGap);
        new[] { "\n", "\r\n", "\r" }.ShouldContain(insertion.Newline);
        return true;
    }

    private static void ShouldBeIndent(string text) =>
        text.ShouldAllBe(c => c == ' ' || c == '\t', $"\"{text}\" is not spaces and tabs");

    // The first byte after the BOM, whitespace and comments: the root's opening brace in a file that loads.
    private static int RootOffset(byte[] source)
    {
        var i = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;
        while (i < source.Length)
        {
            if (source[i] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r')
            {
                i++;
            }
            else if (source[i] == (byte)'/' && i + 1 < source.Length && source[i + 1] == (byte)'/')
            {
                while (i < source.Length && source[i] is not ((byte)'\n' or (byte)'\r'))
                {
                    i++;
                }
            }
            else if (source[i] == (byte)'/' && i + 1 < source.Length && source[i + 1] == (byte)'*')
            {
                i += 2;
                while (i + 1 < source.Length && !(source[i] == (byte)'*' && source[i + 1] == (byte)'/'))
                {
                    i++;
                }

                i += 2;
            }
            else
            {
                break;
            }
        }

        return i;
    }

    private static MutationCase<byte[]> Draw(Mutator mutator)
    {
        var file = mutator.Pick(MutationCorpus.Files);
        var applied = new List<MutationKind>();
        var input = mutator.OneIn(4) ? file.Bytes : mutator.Mutate(file.Bytes, applied);
        return new MutationCase<byte[]>(input, input.Length, file.Name, applied, MutationHarness.ShowBytes);
    }
}

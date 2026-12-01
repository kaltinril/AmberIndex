using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Seeded random edit sequences over the corpus (T03.10.2): value edits, descriptions, adds, deletes, renames and moves
/// (through a token set of the one document), on real paths
/// and on wrong ones, in both load modes. After every edit the document keeps the edit-safety invariants: a refused edit
/// leaves the bytes, tree, findings and version exactly as they were; an applied edit leaves the model its saved bytes
/// load as, with the same findings, and the version moves only when the bytes did; and no edit adds an error-severity
/// finding. A failure names the seed, the case and the edit sequence; a long run uses the mutation knobs (CLAUDE.md).
/// </summary>
public sealed class EditSequenceTests
{
    private const int CasesPerSeed = 25;
    private const int EditsPerCase = 8;

    private static readonly double[] Numbers = [0, 1.5, -2, 140, 1e21, 0.1];
    private static readonly string?[] Types = [null, "number", "color", "dimension", "custom", "boolean"];
    private static readonly string?[] Descriptions = [null, "Note.", "Says \"hi\"\n\ttwice \u00e9", ""];

    private static readonly string[] RawValues =
    [
        "true", "1", "-0.5", "\"text\"", "null", "[1, 2]", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}",
        "{\n  \"value\": 4,\n    \"unit\": \"px\"\n}", "{\"a\": {\"b\": [\"{nowhere}\"]}}", "\"{a..b}\"", "{\"a\": 1, \"a\": 2}",
        "\"\\ud800\"", "1 2", "",
    ];

    // In the normal suite, the corpus files up to Mutator.MaxLength, the cap every mutation test keeps a case under: each
    // edit here reloads the file and snapshots its whole model, which on a larger file (github-primer) can pass the
    // harness's per-case time guard on a machine busy with the parallel suite. The long run, which runs alone, draws every
    // file.
    private static readonly IReadOnlyList<NamedBytes> Files =
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(MutationHarness.IterationsVariable))
            ? MutationCorpus.Files.Where(file => file.Bytes.Length <= Mutator.MaxLength).ToList()
            : MutationCorpus.Files;

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edit_sequences_keep_the_edit_safety_invariants(ulong seed)
    {
        var refusing = 0;
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, run =>
        {
            var (appliedHere, refusedHere) = Play(run);
            refusing += refusedHere > 0 ? 1 : 0;
            return appliedHere > 0;
        });

        // Cases, not edits, as shares of the cases drawn, which a new fixture shifts. Over the fixed seeds and five more seed
        // sets the lowest shares seen were 88% of cases applying an edit and every case refusing one.
        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 2, "cases with an applied edit"),
            () => refusing.ShouldBeGreaterThan(result.Cases / 2, "cases with a refused edit"));
    }

    private static MutationCase<EditRun> Draw(Mutator mutator)
    {
        var file = mutator.Pick(Files);
        var run = new EditRun(file.Bytes, mutator.OneIn(2), (ulong)mutator.Next(int.MaxValue) * 2654435761UL);
        return new MutationCase<EditRun>(run, file.Bytes.Length, file.Name, [], r => $"Strict = {r.Strict}, edit seed 0x{r.EditSeed:X}: " + string.Join("; ", r.Log));
    }

    private static (int Applied, int Refused) Play(EditRun run)
    {
        var options = new TokenLoadOptions { Strict = run.Strict };
        var document = TokenDocument.Load(run.Bytes, options);
        var set = new TokenSet();
        set.AddLayer(document);
        var random = new SplitMix64(run.EditSeed);
        var (applied, refused) = (0, 0);
        run.Log.Clear();
        for (var step = 0; step < EditsPerCase; step++)
        {
            var (name, edit) = NextEdit(document, set, random, step);
            run.Log.Add(name);
            var bytes = document.ToUtf8Bytes();
            var root = document.Root;
            var errors = document.Errors;
            var version = document.Version;

            var result = edit(document);

            if (!result.Applied)
            {
                refused++;
                result.Error.Severity.ShouldBe(TokenErrorSeverity.Error, name);
                document.ToUtf8Bytes().ShouldBe(bytes, $"{name}: a refused edit changes no byte");
                document.Root.ShouldBeSameAs(root, name);
                document.Errors.ShouldBeSameAs(errors, name);
                document.Version.ShouldBe(version, name);
                continue;
            }

            applied++;
            var edited = document.ToUtf8Bytes();
            document.Version.ShouldBe(edited.SequenceEqual(bytes) ? version : version + 1, $"{name}: the version moves only with the bytes");
            ErrorCount(document.Errors).ShouldBeLessThanOrEqualTo(ErrorCount(errors), $"{name}: no edit adds an error");
            var reloaded = TokenDocument.Load(edited, options);
            EditPairs.Describe(document.Errors).ShouldBe(EditPairs.Describe(reloaded.Errors), name);
            ModelSnapshot.Of(document).ShouldBe(ModelSnapshot.Of(reloaded), name);
        }

        return (applied, refused);
    }

    // One edit, mostly on a path the document holds, sometimes on one it does not, with arguments that are sometimes wrong.
    private static (string Name, Func<TokenDocument, TokenEditResult> Edit) NextEdit(TokenDocument document, TokenSet set, SplitMix64 random, int step)
    {
        var (tokens, groups) = Paths(document);
        string Any(List<string> paths) => paths.Count == 0 || random.Next(10) == 0 ? "no.such.path" : paths[random.Next(paths.Count)];
        string Token() => Any(tokens);
        string Group() => groups.Count == 0 ? string.Empty : groups[random.Next(groups.Count)];
        string Child(string prefix) => (prefix.Length == 0 ? string.Empty : prefix + ".") + "new" + step.ToString(CultureInfo.InvariantCulture);
        string Raw() => random.Next(4) == 0 && tokens.Count > 0 ? "\"{" + Token() + "}\"" : RawValues[random.Next(RawValues.Length)];

        switch (random.Next(10))
        {
            case 0:
            {
                var (path, value) = (Token(), Numbers[random.Next(Numbers.Length)]);
                return ($"SetValue({path}, {value.ToString("R", CultureInfo.InvariantCulture)})", d => d.SetValue(path, value));
            }

            case 1:
            {
                var (path, target) = (Token(), Token());
                return ($"SetAlias({path}, {target})", d => d.SetAlias(path, target));
            }

            case 2:
            {
                var (path, raw) = (Token(), Raw());
                return ($"SetRawValue({path}, {MutationHarness.ShowText(raw)})", d => d.SetRawValue(path, raw));
            }

            case 3:
            {
                var path = random.Next(2) == 0 ? Token() : Any(groups);
                var description = Descriptions[random.Next(Descriptions.Length)];
                return ($"SetDescription({path}, {Show(description)})", d => d.SetDescription(path, description));
            }

            case 4:
            case 5:
            {
                var path = random.Next(6) == 0 ? Child(Child(Group())) : Child(Group());
                var (type, raw, description) = (Types[random.Next(Types.Length)], Raw(), Descriptions[random.Next(Descriptions.Length)]);
                var index = random.Next(3) == 0 ? random.Next(4) : -1;
                return index < 0
                    ? ($"AddToken({path}, {Show(type)}, {MutationHarness.ShowText(raw)}, {Show(description)})", d => d.AddToken(path, type, raw, description))
                    : ($"AddToken({path}, {Show(type)}, {MutationHarness.ShowText(raw)}, {Show(description)}, {index})", d => d.AddToken(path, type, raw, description, index));
            }

            case 6:
            {
                var path = Child(Group());
                return ($"AddGroup({path})", d => d.AddGroup(path));
            }

            case 8:
            {
                var path = random.Next(2) == 0 ? Token() : Any(groups);
                var name = random.Next(8) == 0 ? "bad.name" : "renamed" + step.ToString(CultureInfo.InvariantCulture);
                return ($"Rename({path}, {name})", _ => set.Rename(path, name));
            }

            case 9:
            {
                var path = random.Next(2) == 0 ? Token() : Any(groups);
                var parent = Group();
                return ($"Move({path}, {parent})", _ => set.Move(path, parent));
            }

            default:
            {
                var path = random.Next(2) == 0 ? Token() : Any(groups);
                return ($"Delete({path})", d => d.Delete(path));
            }
        }
    }

    // Every addressable token and group path, groups including the root (the empty path).
    private static (List<string> Tokens, List<string> Groups) Paths(TokenDocument document)
    {
        var (tokens, groups) = (new List<string>(), new List<string>());
        if (document.Root is not { } root)
        {
            return (tokens, groups);
        }

        var open = new Stack<ObjectNode>();
        open.Push(root);
        while (open.Count > 0)
        {
            var node = open.Pop();
            if (!node.IsAddressable)
            {
                continue;
            }

            if (node.Kind == NodeKind.Group)
            {
                groups.Add(node.Path);
                foreach (var member in node.Members)
                {
                    if (member.Node is { } child)
                    {
                        open.Push(child);
                    }
                }
            }
            else
            {
                tokens.Add(node.Path);
            }
        }

        return (tokens, groups);
    }

    private static int ErrorCount(IReadOnlyList<TokenError> errors) => errors.Count(e => e.Severity == TokenErrorSeverity.Error);

    private static string Show(string? text) => text is null ? "null" : MutationHarness.ShowText(text);

    private sealed class EditRun
    {
        public EditRun(byte[] bytes, bool strict, ulong editSeed)
        {
            Bytes = bytes;
            Strict = strict;
            EditSeed = editSeed;
        }

        public byte[] Bytes { get; }

        public bool Strict { get; }

        public ulong EditSeed { get; }

        public List<string> Log { get; } = [];
    }
}

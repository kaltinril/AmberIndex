using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AmberIndex.Internal.Values;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of every <see cref="TokenValueParsers"/> parser, single-value and composite (T13.3.1). Every token
/// <c>$value</c> in the fixtures plus synthetic values of each type is mutated, and each mutant goes to all twelve
/// parsers, whatever its declared type. No parser may throw; each must give the same outcome twice, the same outcome
/// for the value alone and in place inside its file, and the same value for the text rewritten by an independent
/// writer (System.Text.Json's <see cref="JsonDocument"/> and <see cref="Utf8JsonWriter"/>: comments, whitespace,
/// trailing commas and string escapes change, the JSON does not). The documented outcome invariants hold too: a
/// success carries at most a warning, a failure leaves the value <c>default</c>, and a composite lists references
/// exactly when it fails with <see cref="ValueParseError.UnresolvedReference"/>, each one inside the value.
/// </summary>
public sealed class ValueParserMutationTests
{
    private const int CasesPerSeed = 1500;

    private static readonly JsonDocumentOptions LenientDocument = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly Parser[] Parsers =
    [
        Single<TokenDimension>("dimension", TokenValueParsers.TryParseDimension),
        Single<TokenDuration>("duration", TokenValueParsers.TryParseDuration),
        Single<TokenColor>("color", TokenValueParsers.TryParseColor),
        Single<TokenFontWeight>("fontWeight", TokenValueParsers.TryParseFontWeight),
        Single<TokenFontFamily>("fontFamily", TokenValueParsers.TryParseFontFamily),
        Single<TokenCubicBezier>("cubicBezier", TokenValueParsers.TryParseCubicBezier),
        Composite<TokenStrokeStyle>("strokeStyle", TokenValueParsers.TryParseStrokeStyle),
        Composite<TokenBorder>("border", TokenValueParsers.TryParseBorder),
        Composite<TokenTransition>("transition", TokenValueParsers.TryParseTransition),
        Composite<TokenShadow>("shadow", TokenValueParsers.TryParseShadow),
        Composite<TokenGradient>("gradient", TokenValueParsers.TryParseGradient),
        Composite<TokenTypography>("typography", TokenValueParsers.TryParseTypography),
    ];

    private delegate bool SingleParser<T>(RawTokenValue raw, out T value, out ValueParseError error);

    private delegate bool CompositeParser<T>(RawTokenValue raw, out T value, out ValueParseError error, out IReadOnlyList<ValueReference> references);

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_values_never_throw_and_parse_the_same_alone_in_place_and_rewritten(ulong seed)
    {
        var rewriteComparisons = 0;
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, mutant =>
        {
            if (!StartsWithValue(mutant.Value))
            {
                // The reader never yields such a span; the checking constructor refuses it (RawTokenValueMutationTests).
                Should.Throw<ArgumentException>(() => new RawTokenValue(mutant.Value, 0, mutant.Value.Length, mutant.Type));
                return false;
            }

            var alone = new RawTokenValue(mutant.Value, 0, mutant.Value.Length, mutant.Type);
            var inPlace = new RawTokenValue(mutant.Seed.FileWith(mutant.Value), mutant.Seed.Start, mutant.Value.Length, mutant.Type);
            var rewritten = Rewrite(mutant.Value);
            var acceptedByAny = false;
            foreach (var parser in Parsers)
            {
                var outcome = parser.Parse(alone);
                CheckInvariants(parser, outcome, mutant.Value);
                parser.Parse(alone).ShouldBe(outcome, $"{parser.Type}: parsed twice");
                parser.Parse(inPlace).ShouldBe(outcome, $"{parser.Type}: in place inside its file");

                // Text that is not one well-formed value with decodable strings is judged before any rewrite could be.
                if (rewritten is not null && outcome.Error is not (ValueParseError.MalformedJson or ValueParseError.InvalidString))
                {
                    var fromRewrite = parser.Parse(new RawTokenValue(rewritten, 0, rewritten.Length, mutant.Type));
                    fromRewrite.WithoutOffsets().ShouldBe(outcome.WithoutOffsets(), $"{parser.Type}: rewritten by System.Text.Json as {MutationHarness.ShowBytes(rewritten)}");
                    rewriteComparisons++;
                }

                acceptedByAny |= outcome.Ok;
            }

            return acceptedByAny;
        });

        TestContext.Current.TestOutputHelper?.WriteLine($"{rewriteComparisons} outcomes compared with the System.Text.Json rewrite");
        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 20, "mutants some parser accepts"),
            () => result.Rejected.ShouldBeGreaterThan(result.Cases / 4, "mutants every parser rejects"),
            () => rewriteComparisons.ShouldBeGreaterThan(result.Cases, "outcomes compared with the rewritten text"));
    }

    private static void CheckInvariants(Parser parser, Outcome outcome, byte[] value)
    {
        if (outcome.Ok)
        {
            outcome.Error.ShouldBeOneOf(
                [ValueParseError.None, ValueParseError.LegacyStringForm, ValueParseError.InvalidHex, ValueParseError.UnknownMember, ValueParseError.HexString],
                $"{parser.Type}: a success carries at most a warning");
            outcome.References.ShouldBeEmpty($"{parser.Type}: a success lists no references");
            return;
        }

        outcome.Error.ShouldNotBeOneOf(
            [ValueParseError.None, ValueParseError.LegacyStringForm, ValueParseError.InvalidHex, ValueParseError.UnknownMember, ValueParseError.HexString],
            $"{parser.Type}: a failure has a failure reason");
        outcome.ValueIsDefault.ShouldBeTrue($"{parser.Type}: a failure leaves the value default, not {outcome.Value}");
        if (!parser.IsComposite)
        {
            return;
        }

        (outcome.References.Count > 0).ShouldBe(outcome.Error == ValueParseError.UnresolvedReference, $"{parser.Type}: references exactly when the error is UnresolvedReference");
        foreach (var reference in outcome.Raw)
        {
            reference.Start.ShouldBeGreaterThanOrEqualTo(0, $"{parser.Type}: {reference}");
            reference.Length.ShouldBeGreaterThan(0, $"{parser.Type}: {reference}");
            (reference.Start + reference.Length).ShouldBeLessThanOrEqualTo(value.Length, $"{parser.Type}: {reference} ends inside the value");

            // The offset is the reference's own first byte: the quote of an alias, the brace of a $ref object.
            var expectedFirst = reference.Syntax == ValueReferenceSyntax.Curly ? '"' : reference.IsReference ? '{' : (char?)null;
            if (expectedFirst is { } first)
            {
                ((char)value[reference.Start]).ShouldBe(first, $"{parser.Type}: {reference} at {reference.Start}");
            }
            if (reference.Pointer.Length > 0)
            {
                reference.Pointer[0].ShouldBe('/', $"{parser.Type}: {reference} is an RFC 6901 pointer");
            }
        }
    }

    // The JSON rewritten by System.Text.Json, or null when it will not read it (too deep, or not one lenient value).
    private static byte[]? Rewrite(byte[] value)
    {
        try
        {
            using var document = JsonDocument.Parse(value, LenientDocument);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                document.RootElement.WriteTo(writer);
            }

            return stream.ToArray();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool StartsWithValue(byte[] value)
    {
        foreach (var b in value)
        {
            if (b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r')
            {
                continue;
            }

            return b is (byte)'{' or (byte)'[' or (byte)'"' or (byte)'-' or (>= (byte)'0' and <= (byte)'9') or (byte)'t' or (byte)'f' or (byte)'n';
        }

        return false;
    }

    private static MutationCase<Mutant> Draw(Mutator mutator)
    {
        var seed = mutator.Pick(MutationCorpus.Values);
        var applied = new List<MutationKind>();
        var value = mutator.OneIn(16) ? seed.CopyValue() : mutator.Mutate(seed.CopyValue(), applied);
        var mutant = new Mutant(seed, value);
        return new MutationCase<Mutant>(mutant, value.Length, seed.Origin, applied, m => (m.Type ?? "untyped") + ": " + MutationHarness.ShowBytes(m.Value));
    }

    private static Parser Single<T>(string type, SingleParser<T> parse)
        where T : struct =>
        new(type, isComposite: false, raw =>
        {
            var ok = parse(raw, out var value, out var error);
            return new Outcome(ok, error, value, value.Equals(default(T)), []);
        });

    private static Parser Composite<T>(string type, CompositeParser<T> parse)
        where T : struct =>
        new(type, isComposite: true, raw =>
        {
            var ok = parse(raw, out var value, out var error, out var references);
            return new Outcome(ok, error, value, value.Equals(default(T)), references);
        });

    private sealed class Mutant
    {
        public Mutant(ValueSeed seed, byte[] value)
        {
            Seed = seed;
            Value = value;
        }

        public ValueSeed Seed { get; }

        public string? Type => Seed.Type;

        public byte[] Value { get; }
    }

    private sealed class Parser
    {
        public Parser(string type, bool isComposite, Func<RawTokenValue, Outcome> parse)
        {
            Type = type;
            IsComposite = isComposite;
            Parse = parse;
        }

        public string Type { get; }

        public bool IsComposite { get; }

        public Func<RawTokenValue, Outcome> Parse { get; }
    }

    // One parse's outcome. Equality is the value's own Equals plus its text (ToString, which also exercises the
    // formatter on every parsed number), the error, and each reference with or without its offsets.
    private sealed class Outcome : IEquatable<Outcome>
    {
        private readonly bool _withOffsets;

        public Outcome(bool ok, ValueParseError error, object value, bool valueIsDefault, IReadOnlyList<ValueReference> references, bool withOffsets = true)
        {
            Ok = ok;
            Error = error;
            Value = value;
            ValueIsDefault = valueIsDefault;
            Raw = references;
            _withOffsets = withOffsets;
            Text = value.ToString() ?? string.Empty;
            References = references.Select(r => r + (withOffsets ? $" at {r.Start}+{r.Length}" : string.Empty)).ToArray();
        }

        public bool Ok { get; }

        public ValueParseError Error { get; }

        public object Value { get; }

        public bool ValueIsDefault { get; }

        public string Text { get; }

        public IReadOnlyList<ValueReference> Raw { get; }

        public IReadOnlyList<string> References { get; }

        public Outcome WithoutOffsets() => new(Ok, Error, Value, ValueIsDefault, Raw, withOffsets: false);

        public bool Equals(Outcome? other) =>
            other is not null
            && Ok == other.Ok
            && Error == other.Error
            && Value.Equals(other.Value)
            && Text == other.Text
            && _withOffsets == other._withOffsets
            && References.SequenceEqual(other.References);

        public override bool Equals(object? obj) => Equals(obj as Outcome);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text) ^ (int)Error;

        public override string ToString() => $"{Ok} {Error} {Text} [{string.Join("; ", References)}]";
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using AmberIndex.Tests.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="TokenDocument.Load(ReadOnlySpan{byte}, TokenLoadOptions)"/> and its overloads
/// (T13.3.1, the loader part), over mutants of every corpus file and of synthetic seeds. Through bytes, a stream, a
/// stream that delivers one byte per read and a string, in lenient and Strict mode alike, a load never throws, reports
/// the same errors twice and on every route, keeps the input bytes exactly, reports only positions inside the text, and
/// agrees with an independent route (<see cref="JsonDocument"/> and the UTF-8 decoder) on whether and why the document
/// cannot load. Strict never reports fewer findings than lenient and never keeps different bytes.
/// </summary>
public sealed class LoaderMutationTests
{
    private const int BytesCasesPerSeed = 300;
    private const int StringCasesPerSeed = 150;

    private static readonly TokenLoadOptions Lenient = new();
    private static readonly TokenLoadOptions Strict = new() { Strict = true };

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UTF8Encoding ReplacingUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    // The kinds a document that cannot load reports, alone (TokenDocument.Errors remarks).
    private static readonly TokenErrorKind[] DocumentKinds =
    [
        TokenErrorKind.MalformedJson, TokenErrorKind.MissingRootValue, TokenErrorKind.InvalidUtf8,
        TokenErrorKind.UnsupportedEncoding, TokenErrorKind.NestingTooDeep,
    ];

    private static readonly JsonDocumentOptions LenientDocument = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = 1 << 20,
    };

    private static readonly JsonDocumentOptions LenientDocumentAtLimit = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = 64,
    };

    private static readonly byte[] CommentBlock = Encoding.ASCII.GetBytes(" /* c, } */ ");
    private static readonly byte[] CommentLine = Encoding.ASCII.GetBytes(" // c, ]\n");

    private static readonly Lazy<IReadOnlyList<NamedBytes>> LazySyntheticFiles = new(LoadSyntheticFiles);

    private static readonly Lazy<IReadOnlyList<ValueSeed>> SyntheticValueSeeds = new(() =>
        MutationCorpus.Values.Where(v => v.Origin.StartsWith("synthetic", StringComparison.Ordinal)).ToList());

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    /// <summary>Escaped unpaired surrogates in every place a name or string lives; each is well-formed JSON.</summary>
    public static TheoryData<string> EscapedSurrogateFiles => new()
    {
        "{\"\\ud800\": {\"t\": {\"$type\": \"number\", \"$value\": 1}}}",
        "{\"g\": {\"\\udc00\": {\"$type\": \"number\", \"$value\": 1}}}",
        "{\"\\ud800\": {\"$type\": \"number\", \"$value\": 1}, \"\\udc00\": {\"$type\": \"number\", \"$value\": 2}}",
        "{\"a\\ud800b\": {\"$type\": \"number\", \"$value\": 1}, \"a\\udbffb\": {\"$type\": \"number\", \"$value\": 2}}",
        "{\"\\udc00\\ud800\": {\"$type\": \"number\", \"$value\": 1}}",
        "{\"t\": {\"$type\": \"\\ud800\", \"$value\": 1}}",
        "{\"t\": {\"$type\": \"num\\udfffber\", \"$value\": 1}}",
        "{\"g\": {\"$type\": \"\\udbff\", \"t\": {\"$value\": 1}}}",
        "{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$type\": \"number\", \"$value\": \"{\\ud800}\"}}",
        "{\"a\": {\"$type\": \"number\", \"$value\": 1}, \"t\": {\"$type\": \"number\", \"$value\": \"{a.\\udc00}\"}}",
        "{\"t\": {\"$value\": \"{\\ud800.\\udc00}\"}}",
        "{\"t\": {\"$type\": \"dimension\", \"$value\": {\"value\": 1, \"unit\": \"{\\ud800}\"}}}",
        "{\"t\": {\"$type\": \"number\", \"$value\": {\"$ref\": \"#/\\ud800/$value\"}}}",
        "{\"t\": {\"$type\": \"number\", \"$value\": {\"$ref\": \"#/a~1\\udc00\"}}}",
        "{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$description\": \"\\ud800\"}}",
        "{\"g\": {\"$description\": \"x\\udfff\", \"t\": {\"$type\": \"number\", \"$value\": 1}}}",
        "{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$deprecated\": \"\\ud800\"}}",
        "{\"g\": {\"$extends\": \"{\\ud800}\"}, \"h\": {\"$extends\": {\"$ref\": \"#/\\udc00\"}}}",
        "{\"t\": {\"$type\": \"number\", \"$value\": 1, \"$extensions\": {\"\\ud800\": \"\\udc00\"}}}",
        "{\"t\": {\"$type\": \"\\ud800\", \"$value\": {\"\\udc00\": [\"\\ud800\"]}}}",
        "{\"\\ud800\": {\"\\ud800\": {\"$type\": \"number\", \"$value\": \"{\\ud800.\\ud800}\"}}}",
        "\uFEFF{\r\n  \"\\ud800\": {\r\n    \"$type\": \"\\udc00\",\r\n    \"$value\": \"{\\ud800}\",\r\n    \"$description\": \"\\udfff\"\r\n  }\r\n}",
        "{\"t\": {\"$type\": \"number\", /* \\ud800 */ \"$value\": 1, \"$description\": \"\\ud800\",},}",
    };

    // Each is reported at the token that is wrong: the value with no comma before it, or the closing bracket or comma
    // where the value after a name belongs.
    private static readonly (string Json, int Line, int Column)[] CommentInPlaceOfACommaOrAValue =
    [
        ("{\"a\": 1 /* c */ \"b\": 2}", 1, 17),
        ("{\"a\": 1 // c\n\"b\": 2}", 2, 1),
        ("{\"a\": 1 // c\r\n\"b\": 2}", 2, 1),
        ("{\"a\": {\"b\": 1} /* c */ \"c\": 2}", 1, 24),
        ("{\"a\": {} /* c */ \"b\": 1}", 1, 18),
        ("{\"a\": [1 /* c */ 2]}", 1, 18),
        ("{\"a\": [1 /* c */ {}]}", 1, 18),
        ("{\"a\": [[1] /* c */ [2]]}", 1, 20),
        ("{\"a\": {\"b\": [1, 2 /* c */ 3]}}", 1, 27),
        ("{\"a\": /* c */ }", 1, 15),
        ("{\"a\": // c\n}", 2, 1),
        ("{\"a\": /* c */ /* d */ }", 1, 23),
        ("{\"a\": /* c */ , \"b\": 1}", 1, 15),
        ("{\"a\": 1 /* c */ \"b\" }", 1, 17),
        ("{\"a\": 1 /* c */ \"b\"}", 1, 17),
        ("{\"a\": 1 // c\n\"b\"\n}", 2, 1),
        ("{\"a\": /* c */ , \"b\" }", 1, 15),
    ];

    // The neighbours that stay valid, with the line:column of each Strict finding (comments and trailing commas).
    // Each file's other findings, the same in both modes: every member that is not an object is a note member (D-03).
    private static readonly (string Json, string StrictPositions, string NoteMembers)[] CommentWhereWhitespaceStands =
    [
        ("{\"a\": [1, /* c */ ]}", "1:9 1:11", "@1:2"),
        ("{\"a\": 1 /* c */ , \"b\": 2}", "1:9", "@1:2 @1:19"),
        ("{\"a\": [/* c */]}", "1:8", "@1:2"),
        ("{/* c */}", "1:2", ""),
        ("{\"a\": [1 /* c */ ]}", "1:10", "@1:2"),
        ("{\"a\": 1 /* c */ }", "1:9", "@1:2"),
        ("{\"a\": /* c */ 1}", "1:7", "@1:2"),
        ("{\"a\": // c\n1}", "1:7", "@1:2"),
        ("/* a */ {\"a\": 1} // b", "1:1 1:18", "@1:10"),
        ("{\"a\": [1, /* c */ 2]}", "1:11", "@1:2"),
        ("{\"a\": [1 /* c */, 2]}", "1:10", "@1:2"),
        ("{\"a\": {\"b\": [1] /* c */, \"c\": {}} /* d */, \"e\": [[1] /* f */, [2]]}", "1:17 1:35 1:54", "a@1:8 @1:44"),
    ];

    public static TheoryData<string, int, int> CommentInPlaceOfACommaOrAValueFiles
    {
        get
        {
            var data = new TheoryData<string, int, int>();
            foreach (var (json, line, column) in CommentInPlaceOfACommaOrAValue)
            {
                data.Add(json, line, column);
            }

            return data;
        }
    }

    public static TheoryData<string, string, string> CommentWhereWhitespaceStandsFiles
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach (var (json, positions, notes) in CommentWhereWhitespaceStands)
            {
                data.Add(json, positions, notes);
            }

            return data;
        }
    }

    private static IReadOnlyList<NamedBytes> SyntheticFiles => LazySyntheticFiles.Value;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_files_load_the_same_on_every_route_and_mode_without_throwing(ulong seed)
    {
        var coverage = new Coverage();

        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(BytesCasesPerSeed), DrawBytes, input => CheckBytes(input, coverage));

        // A share of the cases drawn, with room for the draws a new fixture shifts. NestingTooDeep is about two cases per
        // seed, so some draws have none; Synthetic_seeds_load_as_the_independent_route_predicts compares it every run.
        TestContext.Current.TestOutputHelper?.WriteLine(coverage.ToString());
        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 10, "mutants that load"),
            () => result.Rejected.ShouldBeGreaterThan(result.Cases / 4, "mutants that cannot load"),
            () => coverage.Kinds(TokenErrorKind.MalformedJson).ShouldBeGreaterThan(0, "MalformedJson cases"),
            () => coverage.Kinds(TokenErrorKind.InvalidUtf8).ShouldBeGreaterThan(0, "InvalidUtf8 cases"),
            () => coverage.StrictFindings.ShouldBeGreaterThan(0, "loadable mutants with Strict findings"),
            () => coverage.StringRoutes.ShouldBeGreaterThan(result.Cases / 4, "mutants also loaded as a string"));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Mutated_strings_load_like_their_utf8_or_report_the_first_unpaired_surrogate(ulong seed)
    {
        var coverage = new Coverage();

        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(StringCasesPerSeed), DrawString, text => CheckString(text, coverage));

        // Shares of the cases drawn, each under half the lowest seen over the fixed seeds and five more seed sets (21% of
        // strings load; 5% hold an unpaired surrogate).
        TestContext.Current.TestOutputHelper?.WriteLine(coverage.ToString());
        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 20, "strings that load"),
            () => coverage.UnpairedSurrogates.ShouldBeGreaterThan(result.Cases / 50, "strings holding an unpaired surrogate"),
            () => coverage.StringRoutes.ShouldBeGreaterThan(result.Cases / 4, "well-formed strings compared with their UTF-8 bytes"));
    }

    [Fact]
    public void Synthetic_seeds_load_as_the_independent_route_predicts()
    {
        var coverage = new Coverage();
        var failures = new List<string>();

        foreach (var file in SyntheticFiles)
        {
            try
            {
                CheckBytes(file.Bytes, coverage);
            }
            catch (Exception exception)
            {
                failures.Add(file.Name + ": " + exception.Message);
            }
        }

        failures.ShouldBeEmpty();
        foreach (var kind in DocumentKinds.Append(TokenErrorKind.StrictJsonViolation))
        {
            coverage.Kinds(kind).ShouldBeGreaterThan(0, $"synthetic seeds reporting {kind}");
        }
    }

    [Theory]
    [MemberData(nameof(EscapedSurrogateFiles))]
    public void Escaped_unpaired_surrogate_loads_without_throwing_or_a_document_error(string json)
    {
        var input = StrictUtf8.GetBytes(json);

        var loads = CheckBytes(input, new Coverage());

        loads.ShouldBeTrue("well-formed JSON with an escaped unpaired surrogate loads");
    }

    // Found by the long run: Utf8JsonReader with JsonCommentHandling.Allow takes a comment as the separator between two
    // values, or as the value after a colon. A comment is allowed where whitespace is, never in place of a comma or a value.
    [Theory]
    [MemberData(nameof(CommentInPlaceOfACommaOrAValueFiles))]
    public void Comment_in_place_of_a_comma_or_a_value_is_MalformedJson(string json, int line, int column)
    {
        foreach (var options in new[] { Lenient, Strict })
        {
            var input = StrictUtf8.GetBytes(json);

            var document = TokenDocument.Load(input, options);

            document.Errors.Select(e => $"{e.Kind} {e.Severity} {e.Line}:{e.Column} path={e.Path ?? "(none)"}")
                .ShouldBe([$"MalformedJson Error {line}:{column} path=(none)"], $"Strict = {options.Strict}");
            FirstDifference(document.Source.Span, input).ShouldBe(-1, "kept bytes");
        }
    }

    [Theory]
    [MemberData(nameof(CommentWhereWhitespaceStandsFiles))]
    public void Comment_where_whitespace_stands_loads_and_only_Strict_reports_it(string json, string strictPositions, string noteMembers)
    {
        var input = StrictUtf8.GetBytes(json);

        var lenient = TokenDocument.Load(input, Lenient);
        var strict = TokenDocument.Load(input, Strict);

        string.Join(" ", lenient.Errors.Select(e => $"{e.Kind} {e.Severity} {e.Path}@{e.Line}:{e.Column}"))
            .ShouldBe(NoteMembers(noteMembers, TokenErrorSeverity.Warning), "lenient");
        string.Join(" ", strict.Errors.Where(e => e.Kind != TokenErrorKind.StrictJsonViolation).Select(e => $"{e.Kind} {e.Severity} {e.Path}@{e.Line}:{e.Column}"))
            .ShouldBe(NoteMembers(noteMembers, TokenErrorSeverity.Error), "Strict, other than comments");
        var violations = strict.Errors.Where(e => e.Kind == TokenErrorKind.StrictJsonViolation);
        string.Join(" ", violations.Select(e => $"{e.Line}:{e.Column}")).ShouldBe(strictPositions, "Strict positions");
    }

    private static string NoteMembers(string positions, TokenErrorSeverity severity) =>
        string.Join(" ", positions.Split([' '], StringSplitOptions.RemoveEmptyEntries).Select(p => $"InvalidMember {severity} {p}"));

    // Every property of one byte input; returns whether it loads (no document-level error).
    private static bool CheckBytes(byte[] input, Coverage coverage)
    {
        var lenient = TokenDocument.Load(input, Lenient);
        var strict = TokenDocument.Load(input, Strict);

        // Untouched round trip: the kept bytes are the input, BOM included, whether or not it loads.
        ShouldKeep(lenient, input, "bytes, lenient");
        ShouldKeep(strict, input, "bytes, Strict");

        var lenientErrors = Describe(lenient.Errors);
        var strictErrors = Describe(strict.Errors);

        // Deterministic: a second load reports the same errors.
        ShouldMatch(Describe(TokenDocument.Load(input, Lenient).Errors), lenientErrors, "a second bytes load, lenient");
        ShouldMatch(Describe(TokenDocument.Load(input, Strict).Errors), strictErrors, "a second bytes load, Strict");

        // Every route that carries the same bytes reports the same errors and keeps the same bytes.
        foreach (var (route, document) in new[]
        {
            ("stream, lenient", TokenDocument.Load(new MemoryStream(input, writable: false), Lenient)),
            ("stream, Strict", TokenDocument.Load(new MemoryStream(input, writable: false), Strict)),
            ("one-byte stream, lenient", TokenDocument.Load(new NonSeekableStream(input, maxChunk: 1), Lenient)),
            ("one-byte stream, Strict", TokenDocument.Load(new NonSeekableStream(input, maxChunk: 1), Strict)),
        })
        {
            ShouldKeep(document, input, route);
            ShouldMatch(Describe(document.Errors), route.EndsWith("Strict", StringComparison.Ordinal) ? strictErrors : lenientErrors, route);
        }

        if (TryDecode(input, out var text))
        {
            coverage.StringRoutes++;
            var fromString = TokenDocument.Load(text, Lenient);
            var fromStringStrict = TokenDocument.Load(text, Strict);
            ShouldKeep(fromString, input, "string, lenient");
            ShouldKeep(fromStringStrict, input, "string, Strict");
            ShouldMatch(Describe(fromString.Errors), lenientErrors, "string, lenient");
            ShouldMatch(Describe(fromStringStrict.Errors), strictErrors, "string, Strict");
        }

        CheckErrors(input, lenient.Errors, "lenient");
        CheckErrors(input, strict.Errors, "Strict");
        CheckStrictCoversLenient(lenient.Errors, strict.Errors);

        var fatal = DocumentError(lenient.Errors);
        var expected = ExpectedDocumentError.Of(input);
        CheckAgainstIndependentRoute(input, fatal, expected);

        if (fatal is not null)
        {
            coverage.Count(fatal.Kind);
            return false;
        }

        // Lenient reports nothing that only Strict reports; Strict reports something exactly when the content is not
        // standard JSON (a comment or a trailing comma), which the default JsonDocument options reject.
        lenient.Errors.ShouldNotContain(error => error.Kind == TokenErrorKind.StrictJsonViolation, "lenient StrictJsonViolation");
        var strictFindings = strict.Errors.Count(error => error.Kind == TokenErrorKind.StrictJsonViolation);
        (strictFindings > 0).ShouldBe(!IsStandardJson(input), "Strict findings exactly when the text is not standard JSON");
        if (strictFindings > 0)
        {
            coverage.StrictFindings++;
            coverage.Count(TokenErrorKind.StrictJsonViolation);
        }

        return true;
    }

    // Every property of one string input; returns whether it loads.
    private static bool CheckString(string text, Coverage coverage)
    {
        var lenient = TokenDocument.Load(text, Lenient);
        var strict = TokenDocument.Load(text, Strict);
        var lenientErrors = Describe(lenient.Errors);
        var strictErrors = Describe(strict.Errors);

        ShouldMatch(Describe(TokenDocument.Load(text, Lenient).Errors), lenientErrors, "a second string load, lenient");
        ShouldMatch(Describe(TokenDocument.Load(text, Strict).Errors), strictErrors, "a second string load, Strict");

        var surrogate = IndexOfUnpairedSurrogate(text);
        if (surrogate < 0)
        {
            // A well-formed string loads exactly as its UTF-8 bytes do.
            coverage.StringRoutes++;
            var bytes = StrictUtf8.GetBytes(text);
            ShouldKeep(lenient, bytes, "string, lenient");
            ShouldKeep(strict, bytes, "string, Strict");
            ShouldMatch(lenientErrors, Describe(TokenDocument.Load(bytes, Lenient).Errors), "the string's UTF-8 bytes, lenient");
            ShouldMatch(strictErrors, Describe(TokenDocument.Load(bytes, Strict).Errors), "the string's UTF-8 bytes, Strict");
            return DocumentError(lenient.Errors) is null;
        }

        // An unpaired surrogate has no UTF-8 form: one InvalidUtf8 error at its line and UTF-16 column, in both modes,
        // and the kept bytes are the encoding with each unpaired surrogate replaced by U+FFFD.
        coverage.UnpairedSurrogates++;
        var (line, column) = PositionInString(text, surrogate);
        lenientErrors.Length.ShouldBe(1, "errors for a string with an unpaired surrogate");
        var error = lenient.Errors[0];
        error.ShouldSatisfyAllConditions(
            () => error.Kind.ShouldBe(TokenErrorKind.InvalidUtf8),
            () => error.Severity.ShouldBe(TokenErrorSeverity.Error),
            () => error.Path.ShouldBeNull(),
            () => error.Line.ShouldBe(line, "line of the first unpaired surrogate"),
            () => error.Column.ShouldBe(column, "UTF-16 column of the first unpaired surrogate"));
        strictErrors.ShouldBe(lenientErrors, "Strict with an unpaired surrogate");
        var replaced = ReplacingUtf8.GetBytes(text);
        ShouldKeep(lenient, replaced, "string with an unpaired surrogate, lenient");
        ShouldKeep(strict, replaced, "string with an unpaired surrogate, Strict");
        return false;
    }

    // Each error is well-formed: a defined kind and severity, a message, a position inside the text (or the documented
    // 0/0 for no position), source order, and a document-level error stands alone as an Error with no path.
    private static void CheckErrors(byte[] input, IReadOnlyList<TokenError> errors, string mode)
    {
        var contentStart = HasUtf8Bom(input) ? 3 : 0;
        var previous = (Line: 0, Column: 0);
        foreach (var error in errors)
        {
            var where = $"{mode}: {Describe(error)}";
            Enum.IsDefined(typeof(TokenErrorKind), error.Kind).ShouldBeTrue(where);
            Enum.IsDefined(typeof(TokenErrorSeverity), error.Severity).ShouldBeTrue(where);
            string.IsNullOrWhiteSpace(error.Message).ShouldBeFalse(where);

            if (error.Line == 0 && error.Column == 0)
            {
                continue;
            }

            error.Line.ShouldBeGreaterThanOrEqualTo(1, where);
            error.Column.ShouldBeGreaterThanOrEqualTo(1, where);
            var offset = OffsetOfPosition(input, contentStart, error.Line, error.Column);
            offset.ShouldBeGreaterThanOrEqualTo(0, $"{where}: no place in the text has this line and column");
            (error.Line, error.Column).CompareTo(previous).ShouldBeGreaterThanOrEqualTo(0, $"{where}: not in source order after {previous}");
            previous = (error.Line, error.Column);

            if (error.Kind == TokenErrorKind.StrictJsonViolation)
            {
                // A comment starts with '/'; a trailing comma is the comma.
                (input[offset] is (byte)'/' or (byte)',').ShouldBeTrue($"{where}: points at byte 0x{input[offset]:X2}, not a comment or comma");
            }
        }

        if (DocumentError(errors) is { } fatal)
        {
            errors.Count.ShouldBe(1, $"{mode}: a document-level error stands alone");
            fatal.Severity.ShouldBe(TokenErrorSeverity.Error, mode);
            fatal.Path.ShouldBeNull(mode);
        }
    }

    // Strict changes only which entries are reported and at what severity: every lenient finding is also a Strict one
    // (a warning may become an error, never the reverse), and a document that cannot load fails the same way.
    private static void CheckStrictCoversLenient(IReadOnlyList<TokenError> lenient, IReadOnlyList<TokenError> strict)
    {
        strict.Count.ShouldBeGreaterThanOrEqualTo(lenient.Count, "Strict findings");
        var unmatched = strict.ToList();
        foreach (var error in lenient)
        {
            var match = unmatched.FindIndex(s =>
                s.Kind == error.Kind && s.Line == error.Line && s.Column == error.Column && s.Path == error.Path
                && (s.Severity == error.Severity || s.Severity == TokenErrorSeverity.Error));
            // The message joins every Strict error, so it is built only on a mismatch; built for every error, it would
            // allocate quadratically in the number of findings and trip the harness's allocation budget.
            if (match < 0)
            {
                throw new ShouldAssertException($"lenient {Describe(error)} has no Strict counterpart in [{string.Join("; ", Describe(strict))}]");
            }

            unmatched.RemoveAt(match);
        }

        if (DocumentError(lenient) is not null)
        {
            Describe(strict).ShouldBe(Describe(lenient), "Strict on a document that cannot load");
        }
    }

    private static void CheckAgainstIndependentRoute(byte[] input, TokenError? actual, ExpectedDocumentError expected)
    {
        var shown = actual is null ? "none" : Describe(actual);
        if (expected.Kinds.Length == 0)
        {
            actual.ShouldBeNull($"the independent route loads the document, but the loader reported {shown}");
            return;
        }

        actual.ShouldNotBeNull($"the independent route rejects the document ({expected.Reason}), but the loader reported no document error");
        expected.Kinds.ShouldContain(actual!.Kind, $"the independent route says {expected.Reason}; the loader reported {shown}");

        switch (actual.Kind)
        {
            case TokenErrorKind.UnsupportedEncoding:
                (actual.Line, actual.Column).ShouldBe((1, 1), "UnsupportedEncoding position");
                break;
            case TokenErrorKind.MissingRootValue:
                (actual.Line, actual.Column).ShouldBe((0, 0), "MissingRootValue has no position");
                break;
            case TokenErrorKind.InvalidUtf8:
                // The position of the first byte that starts no well-formed sequence, found by the decoder.
                var invalid = FirstInvalidUtf8Offset(input);
                var position = ReferenceTextPosition.FromOffset(input, HasUtf8Bom(input) ? 3 : 0, invalid);
                (actual.Line, actual.Column).ShouldBe(position, $"InvalidUtf8 position for the first ill-formed byte, at offset {invalid}");
                break;
            case TokenErrorKind.NestingTooDeep:
                var deepOffset = OffsetOfPosition(input, HasUtf8Bom(input) ? 3 : 0, actual.Line, actual.Column);
                (input[deepOffset] is (byte)'{' or (byte)'[').ShouldBeTrue($"NestingTooDeep points at byte 0x{input[deepOffset]:X2}, not a bracket");
                break;
        }
    }

    // A document-level error has no path (phase-02-read.md Decisions); an InvalidUtf8 for an escaped unpaired surrogate
    // in one name or string carries its token's or group's path and leaves the document readable.
    private static TokenError? DocumentError(IReadOnlyList<TokenError> errors) =>
        errors.FirstOrDefault(error => error.Path is null && Array.IndexOf(DocumentKinds, error.Kind) >= 0);

    private static void ShouldKeep(TokenDocument document, byte[] expected, string route) =>
        FirstDifference(document.Source.Span, expected).ShouldBe(-1, $"{route}: the first kept byte that differs from the {expected.Length} expected bytes (kept {document.Source.Length})");

    private static int FirstDifference(ReadOnlySpan<byte> actual, byte[] expected)
    {
        var common = Math.Min(actual.Length, expected.Length);
        for (var i = 0; i < common; i++)
        {
            if (actual[i] != expected[i])
            {
                return i;
            }
        }

        return actual.Length == expected.Length ? -1 : common;
    }

    // Shouldly's ShouldBe allocates several kilobytes per element even when two arrays are equal, which over a
    // document with hundreds of findings trips the harness's allocation budget; it runs only to report a mismatch.
    private static void ShouldMatch(string[] actual, string[] expected, string because)
    {
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
        {
            actual.ShouldBe(expected, because);
        }
    }

    private static string[] Describe(IReadOnlyList<TokenError> errors) => errors.Select(Describe).ToArray();

    private static string Describe(TokenError error) =>
        $"{error.Kind} {error.Severity} {error.Line}:{error.Column} path={error.Path ?? "(none)"} {error.Message}";

    // The offset whose position, by the frozen reference conversion, is (line, column); -1 when no offset has it. The
    // continuation bytes of a sequence share the column of the byte after the sequence, so the last match is the byte
    // that starts at that column, not the middle of the character before it.
    private static int OffsetOfPosition(byte[] source, int contentStart, int line, int column)
    {
        var l = 1;
        var c = 1;
        var found = -1;
        for (var i = contentStart; i <= source.Length; i++)
        {
            if (l == line && c == column)
            {
                found = i;
            }

            if (i == source.Length || l > line || (l == line && c > column))
            {
                return found;
            }

            var b = source[i];
            if (b == (byte)'\n' || (b == (byte)'\r' && (i + 1 >= source.Length || source[i + 1] != (byte)'\n')))
            {
                l++;
                c = 1;
            }
            else if ((b & 0xC0) != 0x80)
            {
                c += b >= 0xF0 ? 2 : 1;
            }
        }

        return found;
    }

    // The first offset at which no well-formed UTF-8 sequence starts: the lead byte gives the sequence length and the
    // strict decoder judges the sequence. The input's length when the whole input is well-formed.
    private static int FirstInvalidUtf8Offset(byte[] input)
    {
        var i = 0;
        while (i < input.Length)
        {
            var lead = input[i];
            var length = lead < 0x80 ? 1 : lead < 0xC0 ? 0 : lead < 0xE0 ? 2 : lead < 0xF0 ? 3 : lead < 0xF8 ? 4 : 0;
            if (length == 0 || i + length > input.Length || !IsUtf8(input, i, length))
            {
                return i;
            }

            i += length;
        }

        return i;
    }

    // The 1-based line and UTF-16 column of index in text: lines break at LF, CR and CRLF; a leading U+FEFF is not a column.
    private static (int Line, int Column) PositionInString(string text, int index)
    {
        var line = 1;
        var lineStart = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;
        for (var i = 0; i < index; i++)
        {
            var c = text[i];
            if (c == '\n' || (c == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, index - lineStart + 1);
    }

    private static int IndexOfUnpairedSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool TryDecode(byte[] input, out string text)
    {
        try
        {
            // GetString keeps a leading BOM as U+FEFF, which the string overload encodes back to the same bytes.
            text = StrictUtf8.GetString(input);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static bool IsUtf8(byte[] input, int start, int length)
    {
        try
        {
            StrictUtf8.GetCharCount(input, start, length);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static bool HasUtf8Bom(byte[] input) => input.Length >= 3 && input[0] == 0xEF && input[1] == 0xBB && input[2] == 0xBF;

    private static ReadOnlyMemory<byte> Content(byte[] input) => input.AsMemory(HasUtf8Bom(input) ? 3 : 0);

    private static bool IsStandardJson(byte[] input)
    {
        try
        {
            using var document = JsonDocument.Parse(Content(input));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static MutationCase<byte[]> DrawBytes(Mutator mutator)
    {
        var (name, bytes) = DrawSeed(mutator);
        if (mutator.OneIn(3))
        {
            bytes = AddLenientSyntax(mutator, bytes);
            name += " with lenient syntax";
        }

        var applied = new List<MutationKind>();
        var input = mutator.OneIn(4) ? bytes : mutator.Mutate(bytes, applied);
        return new MutationCase<byte[]>(input, input.Length, name, applied, MutationHarness.ShowBytes);
    }

    // Inserts comments after structural bytes and trailing commas before closing brackets, which few corpus files have,
    // so Strict findings get compared on many loadable inputs. Inside a string either insertion only changes the string.
    private static byte[] AddLenientSyntax(Mutator mutator, byte[] source)
    {
        var output = new List<byte>(source.Length + 64);
        var lastSignificant = (byte)0;
        foreach (var b in source)
        {
            if ((b is (byte)'}' or (byte)']') && lastSignificant is not ((byte)'{' or (byte)'[' or (byte)',') && mutator.OneIn(3))
            {
                output.Add((byte)',');
            }

            output.Add(b);
            if (b is (byte)'{' or (byte)'[' or (byte)',' or (byte)':' && mutator.OneIn(12))
            {
                output.AddRange(mutator.OneIn(2) ? CommentBlock : CommentLine);
            }

            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r'))
            {
                lastSignificant = b;
            }
        }

        return output.ToArray();
    }

    private static MutationCase<string> DrawString(Mutator mutator)
    {
        var (name, bytes) = DrawSeed(mutator);
        var applied = new List<MutationKind>();
        var text = ReplacingUtf8.GetString(bytes);
        var input = mutator.OneIn(8) ? text : mutator.Mutate(text, applied);
        return new MutationCase<string>(input, input.Length, name, applied, MutationHarness.ShowText);
    }

    // A corpus file most of the time, else a synthetic value file, a corpus or synthetic text in every name and string
    // position, or one of the loader's own synthetic seeds. The returned bytes are never written.
    private static (string Name, byte[] Bytes) DrawSeed(Mutator mutator)
    {
        switch (mutator.Next(20))
        {
            case 0:
            case 1:
            case 2:
                var value = mutator.Pick(SyntheticValueSeeds.Value);
                return (value.Origin, value.FileWith(value.CopyValue()));
            case 3:
            case 4:
            case 5:
                var text = mutator.Pick(MutationCorpus.Texts);
                return ("text " + MutationHarness.ShowText(text.Length > 40 ? text.Substring(0, 40) + "..." : text), WrapText(text, escapeNonAscii: mutator.OneIn(2)));
            case 6:
            case 7:
                var synthetic = mutator.Pick(SyntheticFiles);
                return (synthetic.Name, synthetic.Bytes);
            default:
                var file = mutator.Pick(MutationCorpus.Files);
                return (file.Name, file.Bytes);
        }
    }

    // One text as a group and token name, $type, alias, $description, $extensions key, $ref and $extends.
    private static byte[] WrapText(string text, bool escapeNonAscii)
    {
        var s = Escape(text, escapeNonAscii);
        var json =
            "{\"" + s + "\": {\"$type\": \"" + s + "\", \"$value\": \"{" + s + "}\", \"$description\": \"" + s + "\", "
            + "\"$extensions\": {\"" + s + "\": {\"$ref\": \"" + s + "\"}}}, "
            + "\"g\": {\"$extends\": \"{" + s + "}\", \"t\": {\"$type\": \"number\", \"$value\": {\"$ref\": \"#/" + s + "\"}}}}";
        return StrictUtf8.GetBytes(json);
    }

    private static string Escape(string text, bool escapeNonAscii)
    {
        var escaped = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (c == '"' || c == '\\')
            {
                escaped.Append('\\').Append(c);
            }
            else if (c < ' ' || (escapeNonAscii && c > '\u007E'))
            {
                escaped.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                escaped.Append(c);
            }
        }

        return escaped.ToString();
    }

    // Loader shapes the corpus lacks: every encoding and BOM case, empty and comment-only files, every line ending,
    // non-object roots, nesting at and past the limit, and lenient syntax in every position.
    private static List<NamedBytes> LoadSyntheticFiles()
    {
        var token = "{\"t\": {\"$type\": \"number\", \"$value\": 1}}";
        byte[] Utf8(string text) => StrictUtf8.GetBytes(text);
        byte[] Bom(string text) => Bytes.Concat(Bytes.Hex("EF BB BF"), Utf8(text));
        string Nested(int depth) => string.Concat(Enumerable.Repeat("{\"a\": ", depth - 1)) + "{}" + new string('}', depth - 1);

        return
        [
            new("empty", []),
            new("whitespace", Utf8(" \t\r\n \r \n")),
            new("BOM only", Bytes.Hex("EF BB BF")),
            new("BOM and whitespace", Bom("\r\n  ")),
            new("block comment only", Utf8("/* nothing */")),
            new("line comment only", Utf8("// nothing\n")),
            new("unterminated comment", Utf8("/* nothing")),
            new("BOM CRLF token", Bom(token.Replace(", ", ",\r\n  "))),
            new("CR line endings", Utf8("{\r\"t\": {\r\"$type\": \"number\",\r\"$value\": 1\r}\r}\r")),
            new("mixed line endings", Utf8("{\n\"a\": {\r\n\"$type\": \"number\",\r\"$value\": 1}\n\r,\"b\": 2 x}")),
            new("trailing commas", Utf8("{\"t\": {\"$type\": \"number\", \"$value\": [1, 2,],},}")),
            new("comments everywhere", Utf8("/*a*/{//b\n\"t\"/*c*/:/*d*/{\"$value\"://e\n1/*f*/,/*g*/}/*h*/,/*i*/}/*j*/\n//k")),
            new("comment after a trailing comma", Utf8("{\"a\": 1, /* x */ }")),
            new("comma in a comment", Utf8("{\"a\": 1 /* , */ }")),
            new("non-ASCII lines then an error", Utf8("{\n\"na\u00EFve\u20AC\U0001F600\": 1,\n\"\u8272\": \u00E9}")),
            new("root array", Utf8("[" + token + "]")),
            new("root number", Utf8("  42")),
            new("root string", Utf8("\"{a.b}\"")),
            new("root null", Utf8("null")),
            new("two roots", Utf8(token + token)),
            new("trailing garbage", Utf8(token + " x")),
            new("truncated", Utf8(token.Substring(0, 20))),
            new("BOM in the middle", Bytes.Concat(Utf8("{\"a\": "), Bytes.Hex("EF BB BF"), Utf8("1}"))),
            new("BOM in a string", Bytes.Concat(Utf8("{\"a\": \""), Bytes.Hex("EF BB BF"), Utf8("\"}"))),
            new("two BOMs", Bytes.Concat(Bytes.Hex("EF BB BF EF BB BF"), Utf8(token))),
            new("UTF-16 LE BOM", Bytes.Concat(Bytes.Hex("FF FE"), Encoding.Unicode.GetBytes(token))),
            new("UTF-16 BE BOM", Bytes.Concat(Bytes.Hex("FE FF"), Encoding.BigEndianUnicode.GetBytes(token))),
            new("UTF-32 LE BOM", Bytes.Concat(Bytes.Hex("FF FE 00 00"), new UTF32Encoding(false, false).GetBytes(token))),
            new("UTF-32 BE BOM", Bytes.Concat(Bytes.Hex("00 00 FE FF"), new UTF32Encoding(true, false).GetBytes(token))),
            new("invalid UTF-8 in a string", Bytes.Concat(Utf8("{\"a\": \""), Bytes.Hex("C0 80"), Utf8("\"}"))),
            new("invalid UTF-8 in a comment", Bytes.Concat(Utf8("{\"a\": 1 /* "), Bytes.Hex("ED A0 80"), Utf8(" */}"))),
            new("invalid UTF-8 after a BOM and lines", Bytes.Concat(Bom("{\r\n\"\U0001F600\": \""), Bytes.Hex("F4 90 80 80"), Utf8("\"}"))),
            new("truncated UTF-8 at the end", Bytes.Concat(Utf8("{\"a\": 1}"), Bytes.Hex("E2 82"))),
            new("control character in a string", Utf8("{\"a\": \"x\ty\"}")),
            new("line separator", Utf8("{\"a\":\u2028 1}")),
            new("nesting 63", Utf8(Nested(63))),
            new("nesting 64", Utf8(Nested(64))),
            new("nesting 65", Utf8(Nested(65))),
            new("arrays nesting 65", Utf8("{\"a\": " + new string('[', 64) + new string(']', 64) + "}")),
            new("nesting 65 then truncated", Utf8(string.Concat(Enumerable.Repeat("{\"a\": ", 70)))),
            new("deep root array", Utf8(new string('[', 100) + new string(']', 100))),
            new("syntax error before deep nesting", Utf8("{\"a\": x, \"b\": " + Nested(70) + "}")),
            new("escaped surrogates", Utf8("{\"\\ud800\": {\"$type\": \"\\udc00\", \"$value\": \"{\\udbff}\", \"$description\": \"\\udfff\"}}")),
            .. CommentInPlaceOfACommaOrAValue.Select(c => new NamedBytes("comment in place of a comma or a value: " + c.Json, Utf8(c.Json))),
            .. CommentWhereWhitespaceStands.Select(c => new NamedBytes("comment where whitespace stands: " + c.Json, Utf8(c.Json))),
        ];
    }

    /// <summary>
    /// What an independent route says about a document that cannot load: the UTF-8 decoder, a byte order mark check,
    /// and <see cref="JsonDocument"/> with the loader's lenient syntax, unlimited depth and then the 64-level limit.
    /// </summary>
    private sealed class ExpectedDocumentError
    {
        private ExpectedDocumentError(string reason, params TokenErrorKind[] kinds)
        {
            Reason = reason;
            Kinds = kinds;
        }

        public string Reason { get; }

        /// <summary>The kinds the loader may report; empty when the document loads.</summary>
        public TokenErrorKind[] Kinds { get; }

        public static ExpectedDocumentError Of(byte[] input)
        {
            if (StartsWith(input, 0xFF, 0xFE) || StartsWith(input, 0xFE, 0xFF) || StartsWith(input, 0x00, 0x00, 0xFE, 0xFF))
            {
                return new("a UTF-16 or UTF-32 byte order mark", TokenErrorKind.UnsupportedEncoding);
            }

            if (!IsUtf8(input, 0, input.Length))
            {
                return new("not UTF-8", TokenErrorKind.InvalidUtf8);
            }

            if (HasNoValue(Content(input).Span))
            {
                return new("no JSON value", TokenErrorKind.MissingRootValue);
            }

            JsonValueKind root;
            try
            {
                using var document = JsonDocument.Parse(Content(input), LenientDocument);
                root = document.RootElement.ValueKind;
            }
            catch (JsonException exception)
            {
                // A syntax error after the depth limit is reached is reported as the nesting, which comes first.
                return new("lenient JSON is invalid: " + exception.Message, TokenErrorKind.MalformedJson, TokenErrorKind.NestingTooDeep);
            }

            if (root != JsonValueKind.Object)
            {
                return new("the root is " + root, TokenErrorKind.MalformedJson);
            }

            try
            {
                using var limited = JsonDocument.Parse(Content(input), LenientDocumentAtLimit);
            }
            catch (JsonException)
            {
                return new("nested more than 64 levels", TokenErrorKind.NestingTooDeep);
            }

            return new("loads");
        }

        private static bool StartsWith(byte[] input, params byte[] prefix) =>
            input.Length >= prefix.Length && input.AsSpan(0, prefix.Length).SequenceEqual(prefix);

        // Only whitespace and comments.
        private static bool HasNoValue(ReadOnlySpan<byte> content)
        {
            var reader = new Utf8JsonReader(content, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow });
            try
            {
                while (reader.Read())
                {
                    if (reader.TokenType != JsonTokenType.Comment)
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (JsonException)
            {
                // The reader throws for input with no tokens at all, and for an unterminated comment.
                foreach (var b in content)
                {
                    if (b is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r'))
                    {
                        return false;
                    }
                }

                return true;
            }
        }
    }

    private sealed class Coverage
    {
        private readonly Dictionary<TokenErrorKind, int> kinds = new();

        public int StringRoutes { get; set; }

        public int StrictFindings { get; set; }

        public int UnpairedSurrogates { get; set; }

        public int Kinds(TokenErrorKind kind) => kinds.TryGetValue(kind, out var count) ? count : 0;

        public void Count(TokenErrorKind kind) => kinds[kind] = Kinds(kind) + 1;

        public override string ToString() =>
            $"string routes {StringRoutes}, Strict findings {StrictFindings}, unpaired surrogates {UnpairedSurrogates}, kinds: "
            + string.Join(", ", kinds.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} {pair.Value}"));
    }
}

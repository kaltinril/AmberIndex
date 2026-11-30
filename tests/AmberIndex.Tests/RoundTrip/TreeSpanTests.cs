using System;
using System.Collections.Generic;
using System.Linq;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.RoundTrip;

/// <summary>
/// The document tree locates every key and value by spans over the original bytes (T02.2.2): over every fixture,
/// vendored corpus included, and over inline shapes that move bytes around (a BOM, CRLF, comments after the colon,
/// escapes, non-ASCII text, duplicates), every recorded span slices the source to exactly the key or value text, in
/// both modes, and the kept bytes are the input.
/// </summary>
public sealed class TreeSpanTests
{
    // The fixtures that are TokenDocument.Create's output, {} and a newline (F03.9), hold no member; every other fixture
    // must check some, so a fixture that reads as nothing cannot pass unnoticed.
    private static readonly HashSet<string> EmptyObjects = new(StringComparer.Ordinal) { "empty-object.tokens.json", "Edits/create-add.before.tokens.json" };

    public static TheoryData<string> AllFixtures { get; } = new(Fixture.Names);

    public static TheoryData<string> PositiveDtcgFixtures { get; } =
        new(DtcgFormatSuite.Manifest.Where(test => test.Positive).Select(test => DtcgFormatSuite.Folder + test.Input));

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_builds_a_tree_whose_spans_slice_the_source(string name)
    {
        var input = Fixture.ReadBytes(name);

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(input, new TokenLoadOptions { Strict = strict });

            document.Errors.ShouldNotContain(e => e.Path == null && e.Kind != TokenErrorKind.StrictJsonViolation, $"Strict = {strict}: a document-level error");
            var members = TreeSpans.Check(document);
            if (EmptyObjects.Contains(name))
            {
                members.ShouldBe(0, $"Strict = {strict}: an empty object");
            }
            else
            {
                members.ShouldBeGreaterThan(0, $"Strict = {strict}: members checked");
            }
            document.Source.ToArray().ShouldBe(input);
        }
    }

    [Theory]
    [MemberData(nameof(PositiveDtcgFixtures))]
    public void Positive_dtcg_fixture_reports_no_tree_error(string name)
    {
        var document = TokenDocument.Load(Fixture.ReadBytes(name));

        document.Errors.Where(e => e.Severity == TokenErrorSeverity.Error)
            .Select(e => $"{e.Kind} at {e.Path} {e.Line}:{e.Column}")
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{\"a\": {\"$value\": 1, \"$type\": \"number\"}}")]
    [InlineData("\uFEFF{\r\n  \"a\": {\r\n    \"$value\": 1.50,\r\n    \"$type\": \"number\"\r\n  }\r\n}")]
    [InlineData("{\"a\" : /* c */ {\"$value\" :// c\n 1, \"$type\": \"number\",},}")]
    [InlineData("{\"a\\u0020b\": {\"$val\\u0075e\": \"x\\\"y\\\\\", \"$type\": \"\\u006Eumber\"}}")]
    [InlineData("{\"na\u00EFve\u20AC\U0001F600\": {\"$value\": [1, {\"x\": [true, false, null]}], \"$type\": \"shadow\"}}")]
    [InlineData("{\"a\": {\"$value\": 1}, \"a\": {\"$value\": 2, \"b\": {\"c\": {}}}, \"$extensions\": {\"x\": {\"x\": 1, \"x\": 2}}}")]
    [InlineData("{\"g\": {\"$root\": {\"$value\": 1}, \"r\": {\"$ref\": \"#/g/$root\"}, \"comment\": \"x\", \"$foo\": -0.0e+5}}")]
    [InlineData("{\"\\ud800\": {\"$type\": \"\\udc00\", \"$value\": \"{\\ud800}\", \"$description\": \"\\udfff\"}}")]
    [InlineData("{}")]
    public void Inline_shape_builds_a_tree_whose_spans_slice_the_source(string json)
    {
        var input = Bytes.Utf8(json);

        foreach (var strict in new[] { false, true })
        {
            var document = TokenDocument.Load(input, new TokenLoadOptions { Strict = strict });

            document.Root.ShouldNotBeNull();
            TreeSpans.Check(document);
            document.Source.ToArray().ShouldBe(input);
        }
    }

    [Fact]
    public void Spec_4_DuplicateMemberRoundTrips()
    {
        var input = Bytes.Utf8("{\"a\": {\"$value\": 1,  \"$type\": \"number\"},\n\"a\"  :  {\"$value\": 2, \"$type\": \"number\"}}");

        var document = TokenDocument.Load(input);

        var occurrences = document.Root!.Members.Where(m => m.Name == "a").ToArray();
        occurrences.Length.ShouldBe(2);
        Bytes.Utf8("{\"a\": {\"$value\": 1,  \"$type\": \"number\"}").ShouldBe(input.Skip(occurrences[0].WholeSpan.Start - 1).Take(occurrences[0].WholeSpan.Length + 1).ToArray());
        occurrences[1].WholeSpan.Length.ShouldBe("\"a\"  :  {\"$value\": 2, \"$type\": \"number\"}".Length);
        occurrences[0].SupersededBy.ShouldBeSameAs(occurrences[1]);
        document.Root.Find("a").ShouldBeSameAs(occurrences[1]);
        TreeSpans.Check(document);
        document.Source.ToArray().ShouldBe(input);
    }

    [Fact]
    public void Root_object_span_covers_the_root_and_nothing_around_it()
    {
        var input = Bytes.Utf8("// lead\n  {\"a\": {\"$value\": 1, \"$type\": \"number\"}} \n");

        var document = TokenDocument.Load(input);

        var root = document.Root.ShouldNotBeNull();
        (root.Span.Start, root.Span.End).ShouldBe((10, input.Length - 2));
    }

    [Fact]
    public void A_document_that_cannot_load_has_no_tree()
    {
        TokenDocument.Load("{\"a\": ").Root.ShouldBeNull();
        TokenDocument.Load("[]").Root.ShouldBeNull();
    }
}

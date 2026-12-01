using System;
using System.Collections.Generic;
using System.Threading;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using AmberIndex.Writing;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// The text-splice engine (T03.2.2) and post-edit validation (T03.3.2): one span is replaced in a new buffer, every
/// other byte is kept, the source buffer is never written, and an edit whose text no longer reads as a document is
/// refused with the document unchanged.
/// </summary>
public sealed class TextSpliceTests
{
    [Theory]
    [InlineData(0, 3, "xy", "xydef")]
    [InlineData(2, 2, "1234", "ab1234ef")]
    [InlineData(4, 2, "", "abcd")]
    [InlineData(3, 0, "_", "abc_def")]
    [InlineData(6, 0, "!", "abcdef!")]
    [InlineData(0, 6, "", "")]
    public void Replace_changes_only_the_span(int start, int length, string replacement, string expected)
    {
        var source = Bytes.Utf8("abcdef");

        var result = TextSplice.Replace(source, [new Splice(new TextSpan(start, length), Bytes.Utf8(replacement))]);

        result.ShouldBe(Bytes.Utf8(expected));
        source.ShouldBe(Bytes.Utf8("abcdef"), "the source buffer is never written");
    }

    [Fact]
    public void Replace_applies_every_splice_in_one_copy()
    {
        var source = Bytes.Utf8("abcdef");
        var splices = new[]
        {
            Splice.Insert(0, Bytes.Utf8(">")),
            Splice.Remove(1, 2),
            new Splice(new TextSpan(2, 2), Bytes.Utf8("CD")),
            Splice.Insert(4, Bytes.Utf8("_")),
            Splice.Remove(5, 6),
        };

        var result = TextSplice.Replace(source, splices);

        EditPairs.Text(result).ShouldBe(">aCD_e");
        source.ShouldBe(Bytes.Utf8("abcdef"), "the source buffer is never written");
    }

    [Theory]
    [InlineData(2, 4, 3, 5)]
    [InlineData(3, 4, 1, 2)]
    public void Replace_refuses_splices_out_of_order_or_overlapping(int firstStart, int firstEnd, int secondStart, int secondEnd)
    {
        var splices = new[] { Splice.Remove(firstStart, firstEnd), Splice.Remove(secondStart, secondEnd) };

        Should.Throw<ArgumentException>(() => TextSplice.Replace(Bytes.Utf8("abcdef"), splices)).ParamName.ShouldBe("splices");
    }

    [Fact]
    public void ReplaceText_applies_a_valid_edit_as_the_next_version()
    {
        var before = Fixture.ReadBytes("Edits/set-int.before.tokens.json");
        var document = TokenDocument.Load(before);
        var span = document.FindNode("Enemy.Speed")!.ValueMember!.ValueSpan;

        var result = document.ReplaceText(0, span, Bytes.Utf8("\"{Enemy.Spread}\""));

        result.Applied.ShouldBeTrue();
        document.Version.ShouldBe(1);
        EditAssert.ConfinedTo(before, document.ToUtf8Bytes(), span.Start, span.Length, Bytes.Utf8("\"{Enemy.Spread}\""));
        document.FindNode("Enemy.Speed")!.ValueMember!.ValueKind.ShouldBe(RawValueKind.String);
        TreeSpans.Check(document);
    }

    [Theory]
    [InlineData("12,")]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("1 2")]
    [InlineData("\"unterminated")]
    [InlineData("1 /* open comment")]
    public void ReplaceText_whose_result_is_not_a_document_is_refused_unchanged(string replacement)
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        var span = document.FindNode("Enemy.Speed")!.ValueMember!.ValueSpan;

        EditAssert.Refused(document, d => d.ReplaceText(0, span, Bytes.Utf8(replacement)), TokenErrorKind.MalformedJson);
    }

    // The backstop behind every edit: text that reads as a document but holds more errors than before is refused, with
    // the kind of the first new error.
    [Theory]
    [InlineData("\"\\ud800\"", false, TokenErrorKind.InvalidUtf8)]
    [InlineData("{\"a\": 1, \"a\": 2}", true, TokenErrorKind.DuplicateKey)]
    [InlineData("1 /* note */", true, TokenErrorKind.StrictJsonViolation)]
    public void ReplaceText_that_adds_an_error_is_refused_unchanged(string replacement, bool strict, TokenErrorKind kind)
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"), new TokenLoadOptions { Strict = strict });
        var span = document.FindNode("Enemy.Speed")!.ValueMember!.ValueSpan;

        EditAssert.Refused(document, d => d.ReplaceText(0, span, Bytes.Utf8(replacement)), kind);
    }

    [Fact]
    public void ReplaceText_that_adds_only_a_warning_is_applied()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        var span = document.FindNode("Enemy.Speed")!.ValueMember!.ValueSpan;

        document.ReplaceText(0, span, Bytes.Utf8("{\"a\": 1, \"a\": 2}")).Applied.ShouldBeTrue();

        document.Errors.ShouldContain(e => e.Kind == TokenErrorKind.DuplicateKey && e.Severity == TokenErrorSeverity.Warning);
    }

    [Fact]
    public void ReplaceText_that_nests_too_deep_is_refused_unchanged()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1}}");
        var span = document.FindNode("a")!.ValueMember!.ValueSpan;

        EditAssert.Refused(document, d => d.ReplaceText(0, span, Bytes.Utf8(new string('[', 70) + new string(']', 70))), TokenErrorKind.NestingTooDeep);
    }

    [Fact]
    public void ReplaceText_with_a_span_from_an_earlier_version_throws_and_changes_nothing()
    {
        var document = TokenDocument.Load(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        var span = document.FindNode("Enemy.Spread")!.ValueMember!.ValueSpan;
        document.SetValue("Enemy.Speed", 1234567).Applied.ShouldBeTrue();
        var bytes = document.ToUtf8Bytes();
        var root = document.Root;

        // The span was taken at version 0; the edit to Enemy.Speed moved Enemy.Spread four bytes on.
        Should.Throw<InvalidOperationException>(() => document.ReplaceText(0, span, Bytes.Utf8("2")));

        document.ToUtf8Bytes().ShouldBe(bytes);
        document.Root.ShouldBeSameAs(root);
        document.Version.ShouldBe(1);
    }

    [Fact]
    public void A_reader_on_another_thread_only_ever_sees_whole_versions()
    {
        const int Edits = 300;
        var template = NumberText(Fixture.ReadBytes("Edits/set-int.before.tokens.json"));
        var versions = new HashSet<string>(StringComparer.Ordinal) { template };
        for (var i = 1; i <= Edits; i++)
        {
            versions.Add(template.Replace("120", Value(i)));
        }

        var document = TokenDocument.Load(template);
        var done = 0;
        Exception? writerFailure = null;
        var writer = new Thread(() =>
        {
            try
            {
                for (var i = 1; i <= Edits; i++)
                {
                    if (!document.SetValue("Enemy.Speed", long.Parse(Value(i), System.Globalization.CultureInfo.InvariantCulture)).Applied)
                    {
                        throw new InvalidOperationException("edit " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " was refused");
                    }
                }
            }
            catch (Exception exception)
            {
                writerFailure = exception;
            }
            finally
            {
                Volatile.Write(ref done, 1);
            }
        });

        writer.Start();
        var reads = 0;
        var torn = new List<string>();
        while (Volatile.Read(ref done) == 0 || reads == 0)
        {
            var text = NumberText(document.ToUtf8Bytes());
            if (!versions.Contains(text))
            {
                torn.Add(text);
            }

            reads++;
        }

        writer.Join();
        writerFailure.ShouldBeNull();
        torn.ShouldBeEmpty();
        document.Version.ShouldBe(Edits);
        NumberText(document.ToUtf8Bytes()).ShouldBe(template.Replace("120", Value(Edits)));
    }

    // Values of different lengths, so a version whose bytes mixed two edits could not match any whole version.
    private static string Value(int i) => (i * 1009L).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string NumberText(byte[] bytes) => new System.Text.UTF8Encoding(false, true).GetString(bytes);
}

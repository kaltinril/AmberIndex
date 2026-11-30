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

        var result = TextSplice.Replace(source, new TextSpan(start, length), Bytes.Utf8(replacement));

        result.ShouldBe(Bytes.Utf8(expected));
        source.ShouldBe(Bytes.Utf8("abcdef"), "the source buffer is never written");
    }

    [Fact]
    public void ReplaceText_applies_a_valid_edit_as_the_next_version()
    {
        var before = Fixture.ReadBytes("Edits/set-int.before.tokens.json");
        var document = TokenDocument.Load(before);
        var span = document.FindNode("Enemy.Speed")!.ValueMember!.ValueSpan;

        var result = document.ReplaceText(span, Bytes.Utf8("\"{Enemy.Spread}\""));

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

        EditAssert.Refused(document, d => d.ReplaceText(span, Bytes.Utf8(replacement)), TokenErrorKind.MalformedJson);
    }

    [Fact]
    public void ReplaceText_that_nests_too_deep_is_refused_unchanged()
    {
        var document = TokenDocument.Load("{\"a\": {\"$type\": \"number\", \"$value\": 1}}");
        var span = document.FindNode("a")!.ValueMember!.ValueSpan;

        EditAssert.Refused(document, d => d.ReplaceText(span, Bytes.Utf8(new string('[', 70) + new string(']', 70))), TokenErrorKind.NestingTooDeep);
    }
}

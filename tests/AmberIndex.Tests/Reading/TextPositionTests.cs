using System.Globalization;
using System.Linq;
using System.Text;
using AmberIndex.Reading;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// Strict findings are converted to line and column in one forward pass, so a file with many findings costs
/// one scan, not one scan per finding, and the results equal the per-offset conversion it replaced.
/// </summary>
public sealed class TextPositionTests
{
    private const int TokenCount = 2000;

    [Fact]
    public void Converting_ascending_offsets_scans_each_byte_at_most_once()
    {
        var source = ManyFindings(TokenCount);
        var position = new TextPosition(source, contentStart: 0);

        for (var offset = 0; offset <= source.Length; offset += 7)
        {
            position.MoveTo(offset);
        }

        position.BytesScanned.ShouldBeLessThanOrEqualTo(source.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_pass_matches_converting_each_offset_independently(bool withBom)
    {
        var content = Bytes.Utf8("{\r\n\"a\": \"é€\U0001F600\",\r\"b\": 1\n\n\r\r\n\"c\": [\"\U0001F600x\"]\r}\r");
        var source = withBom ? Bytes.Concat(Bytes.Hex("EF BB BF"), content) : content;
        var contentStart = withBom ? 3 : 0;
        var onePass = new TextPosition(source, contentStart);

        for (var offset = contentStart; offset <= source.Length; offset++)
        {
            var expected = ReferenceTextPosition.FromOffset(source, contentStart, offset);
            onePass.MoveTo(offset).ShouldBe(expected, $"offset {offset.ToString(CultureInfo.InvariantCulture)}, one pass");
            TextPosition.FromOffset(source, contentStart, offset).ShouldBe(expected, $"offset {offset.ToString(CultureInfo.InvariantCulture)}, independent");
        }
    }

    [Fact]
    public void Strict_load_with_many_findings_reports_every_position()
    {
        var source = ManyFindings(TokenCount);

        var document = TokenDocument.Load(source, new TokenLoadOptions { Strict = true });

        // Per token: the trailing comma inside it and its comment; plus the root's trailing comma after the last token.
        document.Errors.Count.ShouldBe((2 * TokenCount) + 1);
        document.Errors.ShouldAllBe(e => e.Kind == TokenErrorKind.StrictJsonViolation && e.Severity == TokenErrorSeverity.Error);
        var positions = document.Errors.Select(e => (e.Line, e.Column)).ToArray();
        positions.Take(2).ToArray().ShouldBe(new[] { (2, 43), (2, 47) });
        positions.Skip(positions.Length - 3).ToArray().ShouldBe(new[] { (TokenCount + 1, 43), (TokenCount + 1, 45), (TokenCount + 1, 47) });
    }

    // The QA repro shape: one token per line, each with a trailing comma and a line comment.
    private static byte[] ManyFindings(int tokenCount)
    {
        var json = new StringBuilder("{\n");
        for (var i = 0; i < tokenCount; i++)
        {
            json.Append("  \"t").Append(i.ToString("D4", CultureInfo.InvariantCulture)).Append("\": {\"$value\": 1, \"$type\": \"number\",}, // c\n");
        }

        json.Append("}\n");
        return Bytes.Utf8(json.ToString());
    }
}

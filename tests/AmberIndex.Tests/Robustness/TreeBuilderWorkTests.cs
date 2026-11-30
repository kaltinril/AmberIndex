using System.Linq;
using System.Text;
using System.Text.Json;
using AmberIndex.Reading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The tree builder's work on hostile input stays linear (QA B1): turning an object into raw content (a <c>$root</c> in a
/// token, a superseded duplicate, a child of a token) looks only at the findings recorded inside that object, so a file
/// repeating such objects costs one look per finding, never one per finding recorded before it. Counted, not timed.
/// </summary>
public sealed class TreeBuilderWorkTests
{
    private const int Repeats = 5000;

    [Theory]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", ", "\"$root\": {\"x\": 1, \"x\": 2}", "}}", 2 * Repeats)]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", ", "\"$root\": {}", "}}", Repeats)]
    [InlineData("{\"g\": {", "\"a\": {\"$value\": 1, \"$description\": 5, \"x\": 1, \"x\": 2}", "}}", (2 * Repeats) + 1)]
    [InlineData("{\"t\": {\"$value\": 1, \"$type\": \"number\", ", "\"c#\": {\"$description\": 5, \"x\": 1, \"x\": 2}", "}}", 2 * Repeats)]
    public void Repeated_raw_objects_cost_linear_work(string head, string item, string tail, int expectedErrors)
    {
        var json = new StringBuilder(head);
        for (var i = 0; i < Repeats; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append(item.Replace("#", i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        var source = Encoding.UTF8.GetBytes(json.Append(tail).ToString());

        var errors = new ErrorCollector(strict: false);
        var tree = new TreeBuilder(source, contentStart: 0, errors);
        var reader = new Utf8JsonReader(source, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        while (reader.Read())
        {
            tree.Add(ref reader, (int)reader.TokenStartIndex);
        }

        errors.ToErrors(source, contentStart: 0);
        errors.DemotionVisits.ShouldBeLessThanOrEqualTo(10L * Repeats);
        var document = TokenDocument.Load(source);
        document.Errors.Count.ShouldBe(expectedErrors);
        document.Errors.ShouldNotContain(e => e.Path == null);
    }

    // Raw content nested in raw content (QA N-a): every level is a name no path can hold, so each object is raw content
    // of its parent. Each finding is still looked at once, at the outermost raw object, never once per level above it.
    [Fact]
    public void Nested_raw_objects_look_at_each_finding_once()
    {
        const int Levels = 60;
        var json = new StringBuilder("{");
        for (var level = 0; level < Levels; level++)
        {
            json.Append("\"n.").Append(level.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\": {");
        }

        for (var i = 0; i < Repeats; i++)
        {
            json.Append(i == 0 ? string.Empty : ", ").Append("\"x\": 1");
        }

        var source = Encoding.UTF8.GetBytes(json.Append('}', Levels + 1).ToString());

        var errors = new ErrorCollector(strict: false);
        var tree = new TreeBuilder(source, contentStart: 0, errors);
        var reader = new Utf8JsonReader(source, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        while (reader.Read())
        {
            tree.Add(ref reader, (int)reader.TokenStartIndex);
        }

        errors.ToErrors(source, contentStart: 0);
        errors.DemotionVisits.ShouldBeLessThanOrEqualTo(errors.Count);
        var document = TokenDocument.Load(source);
        document.Errors.Count(e => e.Kind == TokenErrorKind.DuplicateKey && e.Path == string.Empty).ShouldBe(Repeats - 1);
        document.Errors.Count(e => e.Kind == TokenErrorKind.InvalidName && e.Path == string.Empty).ShouldBe(1);
        document.Errors.Count.ShouldBe(Repeats);
    }
}

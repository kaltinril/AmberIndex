using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>The rename preview's excerpt: what changed between two spellings of a value, in whole JSON strings.</summary>
public sealed class JsonStringsTests
{
    [Theory]
    [InlineData("\"{a.b}\"", "\"{a.cd}\"", "\"{a.b}\"", "\"{a.cd}\"")]
    [InlineData("{ \"color\": \"{a.b}\", \"width\": 1 }", "{ \"color\": \"{x.b}\", \"width\": 1 }", "\"{a.b}\"", "\"{x.b}\"")]
    [InlineData("[\"{a.b}\", 2, \"{a.c}\"]", "[\"{z.b}\", 2, \"{z.c}\"]", "\"{a.b}\", 2, \"{a.c}\"", "\"{z.b}\", 2, \"{z.c}\"")]
    [InlineData("{ \"$ref\": \"#/a\\\"q/b\" }", "{ \"$ref\": \"#/a\\\"q/c\" }", "\"#/a\\\"q/b\"", "\"#/a\\\"q/c\"")]
    [InlineData("{ \"$ref\": \"#/a~1b/x\" }", "{ \"$ref\": \"#/c/x\" }", "\"#/a~1b/x\"", "\"#/c/x\"")]
    public void The_changed_part_is_widened_to_whole_strings(string oldText, string newText, string oldPart, string newPart) =>
        JsonStrings.ChangedParts(oldText, newText).ShouldBe((oldPart, newPart));
}

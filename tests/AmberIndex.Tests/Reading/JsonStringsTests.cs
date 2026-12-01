using System;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// T13.2.3: the scan that finds an escaped unpaired surrogate without the exception <c>Utf8JsonReader</c> throws for it
/// agrees with the reader on every escape shape: a pair decodes, a lone or broken half does not, in either hex case.
/// </summary>
public sealed class JsonStringsTests
{
    [Theory]
    [InlineData("plain")]
    [InlineData("")]
    [InlineData("\\ud800")]
    [InlineData("\\udc00")]
    [InlineData("\\uD800")]
    [InlineData("\\uDBFF\\u0041")]
    [InlineData("\\ud83d\\ude00")]
    [InlineData("x\\ud83d\\ude00y")]
    [InlineData("\\uDBFF\\uDFFF")]
    [InlineData("\\udbff\\udfff")]
    [InlineData("\\ud83d\\ude00\\ud800")]
    [InlineData("\\ud800x")]
    [InlineData("\\ud800\\n")]
    [InlineData("\\ud800\\u0041")]
    [InlineData("\\ud800\\ud800\\udc00")]
    [InlineData("\\udc00\\ud800")]
    [InlineData("\\\\ud800")]
    [InlineData("\\\"\\ud800")]
    [InlineData("\\u00e9\\u0041\\n")]
    public void The_scan_agrees_with_the_reader(string content)
    {
        var json = Encoding.UTF8.GetBytes("\"" + content + "\"");
        var reader = new Utf8JsonReader(json);
        reader.Read();
        var decodes = Decodes(reader);

        JsonStrings.HasUnpairedSurrogate(reader.ValueSpan).ShouldBe(!decodes, content);
        JsonStrings.CanDecode(ref reader).ShouldBe(decodes, content);
        JsonStrings.TryGetString(ref reader, out var text).ShouldBe(decodes, content);
        if (decodes)
        {
            text.ShouldBe(reader.GetString(), content);
        }

        JsonStrings.TextEquals(ref reader, "plain"u8).ShouldBe(content == "plain", content);
    }

    private static bool Decodes(Utf8JsonReader reader)
    {
        try
        {
            reader.GetString();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

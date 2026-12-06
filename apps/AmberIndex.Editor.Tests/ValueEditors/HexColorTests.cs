using AmberIndex.Editor.ValueEditors;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The color editor's hex box: CSS hex in its four lengths, with or without the #, either case.</summary>
public sealed class HexColorTests
{
    [Theory]
    [InlineData("#FF8000", 255, 128, 0, -1)]
    [InlineData("ff8000", 255, 128, 0, -1)]
    [InlineData(" #ff8000 ", 255, 128, 0, -1)]
    [InlineData("#f80", 255, 136, 0, -1)]
    [InlineData("#f808", 255, 136, 0, 136)]
    [InlineData("#FF800080", 255, 128, 0, 128)]
    [InlineData("#00000000", 0, 0, 0, 0)]
    public void Valid_hex_text_reads_its_channels(string text, int red, int green, int blue, int alpha)
    {
        HexColor.TryParse(text, out var color).ShouldBeTrue();
        color.Red.ShouldBe((byte)red);
        color.Green.ShouldBe((byte)green);
        color.Blue.ShouldBe((byte)blue);
        color.Alpha.ShouldBe(alpha < 0 ? null : (byte?)alpha);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#GG0000")]
    [InlineData("##ff8000")]
    [InlineData("rgb(1,2,3)")]
    public void Anything_else_is_refused(string text) => HexColor.TryParse(text, out _).ShouldBeFalse();

    [Theory]
    [InlineData(255, 128, 0, 255, false, "#ff8000")]
    [InlineData(255, 128, 0, 128, false, "#ff800080")]
    [InlineData(10, 171, 205, 255, true, "#0AABCD")]
    public void Format_writes_six_digits_when_opaque_and_eight_otherwise(int red, int green, int blue, int alpha, bool upper, string expected) =>
        HexColor.Format((byte)red, (byte)green, (byte)blue, (byte)alpha, upper).ShouldBe(expected);
}

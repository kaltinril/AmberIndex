using AmberIndex.Editor.ValueEditors;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>How numbers are shown and how dragged or stepped values are rounded.</summary>
public sealed class NumberTextTests
{
    [Theory]
    [InlineData(0.1, "0.1")]
    [InlineData(120, "120")]
    [InlineData(-2.5, "-2.5")]
    [InlineData(1e21, "1E+21")]
    [InlineData(0.30000000000000004, "0.30000000000000004")]
    public void Format_is_the_shortest_invariant_text_that_reads_back_the_same(double value, string expected) =>
        NumberText.Format(value).ShouldBe(expected);

    [Theory]
    [InlineData(12, 0.1, 3, 12.3)]
    [InlineData(0.2, 0.1, 1, 0.3)]
    [InlineData(12.345, 1, 1, 13.345)]
    [InlineData(1, 0.01, -7, 0.93)]
    [InlineData(100, 100, 2, 300)]
    public void Step_adds_whole_increments_without_floating_point_fuzz(double start, double increment, int count, double expected) =>
        NumberText.Step(start, increment, count).ShouldBe(expected);
}

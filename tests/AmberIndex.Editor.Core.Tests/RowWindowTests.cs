using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>T04.4.2: the editor app's tree draws one page of its rows.</summary>
public sealed class RowWindowTests
{
    [Theory]
    [InlineData(0, 10, 35, 0)]
    [InlineData(5, 10, 35, 0)]
    [InlineData(-3, 100, 35, 0)]
    [InlineData(80, 100, 35, 65)]
    [InlineData(40, 100, 35, 40)]
    [InlineData(10, 0, 35, 0)]
    public void The_page_stays_inside_the_list(int first, int rowCount, int pageSize, int expected) =>
        RowWindow.Clamp(first, rowCount, pageSize).ShouldBe(expected);

    [Theory]
    [InlineData(40, 50, 100, 35, 40)]
    [InlineData(40, 10, 100, 35, 10)]
    [InlineData(40, 75, 100, 35, 41)]
    [InlineData(40, 99, 100, 35, 65)]
    [InlineData(40, -1, 100, 35, 40)]
    [InlineData(90, -1, 100, 35, 65)]
    public void Scrolling_into_view_moves_the_page_as_little_as_possible(int first, int index, int rowCount, int pageSize, int expected) =>
        RowWindow.ScrollIntoView(first, index, rowCount, pageSize).ShouldBe(expected);
}

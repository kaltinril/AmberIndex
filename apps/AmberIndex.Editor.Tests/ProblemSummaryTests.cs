using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests;

/// <summary>The problems pane's heading counts problems in plain English.</summary>
public sealed class ProblemSummaryTests
{
    [Theory]
    [InlineData(0, 0, "No problems")]
    [InlineData(1, 0, "1 error")]
    [InlineData(0, 1, "1 warning")]
    [InlineData(1, 1, "1 error, 1 warning")]
    [InlineData(2, 3, "2 errors, 3 warnings")]
    public void The_heading_counts_errors_and_warnings_with_correct_plurals(int errors, int warnings, string expected) =>
        ProblemSummary.Format(errors, warnings).ShouldBe(expected);
}

using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>The editor app's errors pane heading counts problems in plain English.</summary>
public sealed class ProblemSummaryTests
{
    [Theory]
    [InlineData(0, 0, "No problems")]
    [InlineData(1, 0, "Problems: 1 error (click one to select its token)")]
    [InlineData(0, 1, "Problems: 1 warning (click one to select its token)")]
    [InlineData(1, 1, "Problems: 1 error, 1 warning (click one to select its token)")]
    [InlineData(2, 3, "Problems: 2 errors, 3 warnings (click one to select its token)")]
    public void The_heading_counts_errors_and_warnings_with_correct_plurals(int errors, int warnings, string expected) =>
        ProblemSummary.Format(errors, warnings).ShouldBe(expected);
}
